using System.Text.Json.Nodes;

namespace ACLPlugins.Content.Settings
{
    /// <summary>
    /// 全局系统设置，每一节一行。Get* 走缓存并返回新对象，改了不影响缓存，改完 Update*。
    /// </summary>
    public interface ISiteSettingsService
    {
        /// <summary>按类型名读设置节；没存过时返回 new T()。</summary>
        Task<T> GetAsync<T>() where T : class, new();

        Task UpdateAsync<T>(T settings) where T : class;

        /// <summary>按节名读 JSON；没存过返回 null。</summary>
        Task<JsonObject?> GetSectionAsync(string sectionName);

        /// <summary>写设置节；传 null 删除这一节。</summary>
        Task UpdateSectionAsync(string sectionName, JsonObject? section);
    }
}
