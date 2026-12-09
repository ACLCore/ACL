using System;
using System.Threading.Tasks;

namespace ACLPlugins.Core.Users.Pages.Profile
{
    /// <summary>
    /// 个人中心只发起一次加载。Blazor 在 OnInitializedAsync 第一次等待时就会渲染，
    /// 并调用 OnAfterRenderAsync。两次查询叠在同一个 SqlSugar 客户端上时，
    /// PostgreSQL 连接上的报文顺序会被打乱。失败时把第一次的异常交给记录回调，只记一次。
    /// </summary>
    public sealed class UserProfileLoad
    {
        private readonly object _gate = new();
        private Task<bool>? _running;

        public Task<bool> RunOnce(Func<Task> load, Action<Exception>? record = null)
        {
            lock (_gate)
            {
                if (_running != null)
                    return _running;
                _running = Execute(load, record);
                return _running;
            }
        }

        private static async Task<bool> Execute(Func<Task> load, Action<Exception>? record)
        {
            try
            {
                await load().ConfigureAwait(false);
                return true;
            }
            catch (Exception ex)
            {
                record?.Invoke(ex);
                return false;
            }
        }
    }
}
