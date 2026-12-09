using Microsoft.AspNetCore.Mvc.Infrastructure;
using Microsoft.Extensions.Primitives;
using System.Threading;

namespace ACLPlugins.Runtime.Services
{
    public class MyActionDescriptorChangeProvider : IActionDescriptorChangeProvider
    {

        private CancellationTokenSource _tokenSource;

        public MyActionDescriptorChangeProvider()
        {
            _tokenSource = new CancellationTokenSource();
        }

        public IChangeToken GetChangeToken()
        {
            return new CancellationChangeToken(_tokenSource.Token);
        }

        public void HasChanged()
        {
            var oldSource = Interlocked.Exchange(ref _tokenSource, new CancellationTokenSource());
            oldSource.Cancel();
        }
    }
}
