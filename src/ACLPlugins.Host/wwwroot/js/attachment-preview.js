(function () {
    function loadScript(src) {
        var existing = document.querySelector('script[data-acl-src="' + src + '"]');
        if (existing) {
            return existing.dataset.aclReady === '1'
                ? Promise.resolve()
                : new Promise(function (resolve, reject) {
                    existing.addEventListener('load', function () { resolve(); }, { once: true });
                    existing.addEventListener('error', function () { reject(new Error(src)); }, { once: true });
                });
        }
        return new Promise(function (resolve, reject) {
            var script = document.createElement('script');
            script.src = src;
            script.dataset.aclSrc = src;
            script.onload = function () {
                script.dataset.aclReady = '1';
                resolve();
            };
            script.onerror = function () { reject(new Error(src)); };
            document.head.appendChild(script);
        });
    }

    window.AclAttachmentPreview = {
        renderDocx: async function (element, url) {
            if (!element || !url) return;
            await loadScript('/lib/jszip/jszip.min.js');
            await loadScript('/lib/docx-preview/docx-preview.min.js');
            if (!window.docx || !window.docx.renderAsync) {
                throw new Error('Word 预览组件未加载');
            }
            var res = await fetch(url, { credentials: 'same-origin' });
            if (!res.ok) throw new Error('无法读取 Word 文件');
            var blob = await res.blob();
            element.replaceChildren();
            await window.docx.renderAsync(blob, element);
        }
    };
})();
