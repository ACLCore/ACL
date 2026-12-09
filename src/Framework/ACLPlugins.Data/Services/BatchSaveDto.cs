using System.Collections.Generic;

namespace ACLPlugins.Data.Services
{
    public class BatchSaveDto<T>
    {
        public List<T> Inserts { get; set; } = new();
        public List<T> Updates { get; set; } = new();
        public List<T> Deletes { get; set; } = new();
    }
}
