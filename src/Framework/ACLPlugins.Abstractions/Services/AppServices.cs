using System;
using ACLPlugins.Abstractions;

namespace ACLPlugins.Abstractions
{
    public static class AppServices
    {
        private static readonly System.Threading.AsyncLocal<IServiceProvider?> _current = new();
        public static IServiceProvider? Current
        {
            get => _current.Value;
            set => _current.Value = value;
        }
    }
}
