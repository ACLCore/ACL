/** 页面动作由后端声明；每次执行读取最新授权，不能借用父页面的动作。 */
export function createPageActions(view) {
  return {
    can(key) { return view.$can(key); },
    execute(key, payload) {
      if (!this.can(key)) return Promise.reject(new Error('无权限'));
      const binding = view.commands[key];
      if (!binding) return Promise.reject(new Error(`动作 ${key} 未绑定业务命令`));
      return binding.requiresBlazorCircuit
        ? view.$dispatchCommand(binding.command, payload)
        : view.$command(binding.command, payload);
    }
  };
}
