/** One authenticated transport instance. Never share it across user/tenant sessions. */
export function createDataSourceTransport({ request, maxKeys = 200, concurrency = 4, authorizationContext = null }) {
  if (typeof request !== 'function' || !Number.isInteger(maxKeys) || maxKeys < 1 || !Number.isInteger(concurrency) || concurrency < 1)
    throw new TypeError('Invalid transport configuration.');
  let epoch = 0;
  let sessionAbort = new AbortController();
  const pending = new Map();
  const queue = [];
  let active = 0;
  const stable = value => {
    if (value === null || typeof value !== 'object') return JSON.stringify(value);
    if (Array.isArray(value)) return '[' + value.map(stable).join(',') + ']';
    return '{' + Object.keys(value).sort().map(key => JSON.stringify(key) + ':' + stable(value[key])).join(',') + '}';
  };
  const abortError = () => Object.assign(new Error('Selection request aborted.'), {name:'AbortError'});
  function pump() {
    while (active < concurrency && queue.length) {
      const job = queue.shift(); active++;
      Promise.resolve().then(job.run).then(job.resolve, job.reject).finally(() => {active--;pump();});
    }
  }
  function schedule(run) { return new Promise((resolve,reject)=>{queue.push({run,resolve,reject});pump();}); }
  async function perform(url, payload, signal) {
    const requestEpoch = epoch;
    const combinedSignal = signal ? AbortSignal.any([signal, sessionAbort.signal]) : sessionAbort.signal;
    const result = await request(url, payload, combinedSignal);
    if (requestEpoch !== epoch) throw abortError();
    return result;
  }
  function send(sourceKey, payload, signal) {
    return perform(`/api/data-sources/${encodeURIComponent(sourceKey)}/query`, payload, signal);
  }
  async function flush(group) {
    pending.delete(group.id);
    const subscribers = group.subscribers.filter(s => !s.cancelled);
    if (!subscribers.length) return;
    const keys = [...new Set(subscribers.flatMap(s=>s.keys))];
    try {
      const chunks = [];
      for (let i=0;i<keys.length;i+=maxKeys) chunks.push(keys.slice(i,i+maxKeys));
      const pages = await Promise.all(chunks.map(chunk=>schedule(async()=>{
        if (group.epoch !== epoch || subscribers.every(s=>s.cancelled)) throw abortError();
        const result = await send(group.options.sourceKey, {
          purpose:'SelectedValues',
          parameters:group.options.parameters || {}, selectedKeys:chunk
        });
        if (!Array.isArray(result?.items) || !Array.isArray(result?.unavailableKeys)) throw new Error('Invalid resolve response.');
        const wanted = new Set(chunk), seen = new Set();
        for (const key of [...result.items.map(item=>String(item.key)),...result.unavailableKeys]) {
          if (!wanted.has(key) || seen.has(key)) throw new Error('Invalid resolve response keys.');
          seen.add(key);
        }
        if (seen.size !== wanted.size) throw new Error('Incomplete resolve response.');
        return result;
      })));
      if (group.epoch !== epoch) throw abortError();
      const rows = new Map(pages.flatMap(page=>page.items).map(item=>[String(item.key),item]));
      const missing = new Set(pages.flatMap(page=>page.unavailableKeys));
      for (const s of subscribers) if (!s.cancelled) {
        s.cleanup();
        s.resolve({items:s.keys.filter(k=>rows.has(k)).map(k=>rows.get(k)), unavailableKeys:s.keys.filter(k=>missing.has(k))});
      }
    } catch (error) {
      for (const s of subscribers) if (!s.cancelled) {s.cleanup();s.reject(error);}
    }
  }
  return {
    definition(sourceKey, {signal} = {}) {
      return perform(`/api/data-sources/${encodeURIComponent(sourceKey)}/definition`, undefined, signal);
    },
    candidates(options, {signal} = {}) {
      const {sourceKey, parameters = {}, keyword = '', pageIndex = 1, pageSize = 20, sortField, sortOrder, columnFilters, queryValues} = options;
      return send(sourceKey, {purpose:'Candidate',parameters,keyword,pageIndex,pageSize,...(sortField?{sortField,sortOrder}:{}),...(columnFilters && Object.keys(columnFilters).length?{columnFilters}:{}),...(queryValues && Object.keys(queryValues).length?{queryValues}:{})}, signal);
    },
    resolve(options, selectedKeys, {signal} = {}) {
      const keys = [...new Set(selectedKeys.map(String))];
      if (signal?.aborted) return Promise.reject(abortError());
      if (!keys.length) return Promise.resolve({items:[],unavailableKeys:[]});
      // Without an explicit authorization identity, do not merge different callers.
      const identity = options.authorizationContext ?? authorizationContext;
      const id = identity == null ? Symbol() : stable({
        epoch,sourceKey:options.sourceKey,
        parameters:options.parameters || {},authorizationContext:identity
      });
      let group = pending.get(id);
      if (!group) {
        group = {id,options:structuredClone(options),epoch,subscribers:[]};
        pending.set(id,group);queueMicrotask(()=>flush(group));
      }
      return new Promise((resolve,reject)=>{
        const s = {keys,resolve,reject,cancelled:false,cleanup:()=>signal?.removeEventListener('abort',cancel)};
        function cancel(){s.cancelled=true;s.cleanup();reject(abortError());}
        signal?.addEventListener('abort',cancel,{once:true});group.subscribers.push(s);
      });
    },
    invalidate() { epoch++; sessionAbort.abort(); sessionAbort = new AbortController(); }
  };
}
/** Browser adapter uses the application's existing error envelope reader. */
export function createBrowserDataSourceRequest({ fetch: fetchRequest = globalThis.fetch, readApi = globalThis.AclApi?.readApi } = {}) {
  if (typeof fetchRequest !== 'function' || typeof readApi !== 'function') throw new Error('API response reader is required.');
  return async (url, payload, signal) => {
    const response = await fetchRequest(url, payload === undefined ? { signal } : {
      method: 'POST', headers: { 'Content-Type':'application/json' }, body: JSON.stringify(payload), signal
    });
    const parsed = await readApi(response);
    const fallbackMessage = globalThis.AclI18n?.t ? globalThis.AclI18n.t('数据源请求失败') : '数据源请求失败';
    if (!parsed.ok) throw Object.assign(new Error(parsed.message || fallbackMessage), { status:response.status, code:parsed.code });
    return parsed.data;
  };
}
export function getBrowserDataSourceTransport() {
  // Native imports and vue3-sfc-loader share one transport for this document.
  if (!globalThis.__aclDataSourceTransport) {
    const transport = createDataSourceTransport({request:createBrowserDataSourceRequest(), authorizationContext:'document-session'});
    globalThis.__aclDataSourceTransport = transport;
    globalThis.addEventListener('acl:session-changed', () => transport.invalidate());
    globalThis.addEventListener('storage', event => {
      const keys = globalThis.AclStorageKeys;
      if (!event.key || (keys && [keys.AccessToken, keys.CurrentOrgId, keys.CurrentEnterpriseId].includes(event.key))) {
        globalThis.dispatchEvent(new Event('acl:session-changed'));
      }
    });
  }
  return globalThis.__aclDataSourceTransport;
}
