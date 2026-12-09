using ACLPlugins.Core.CodeRule;
using System;
using System.Collections.Concurrent;

namespace ACLPlugins.Core.Foundation.CodeRule.Services
{
    public class InMemorySequenceProvider : ISequenceProvider
    {
        private readonly ConcurrentDictionary<string, int> _counters = new();
        private readonly object _lock = new();

        public int GetNext(string ruleCode, string resetKey)
            => GetNextRange(ruleCode, resetKey, 1);

        public int GetNextRange(string ruleCode, string resetKey, int count)
        {
            if (count < 1)
                throw new ArgumentOutOfRangeException(nameof(count), count, "count 必须 ≥ 1");

            resetKey = SequenceResetKey.Normalize(resetKey);
            string key = $"{ruleCode}::{resetKey}";
            lock (_lock)
            {
                if (!_counters.ContainsKey(key))
                    _counters[key] = 0;

                var first = _counters[key] + 1;
                _counters[key] += count;
                return first;
            }
        }
    }
}
