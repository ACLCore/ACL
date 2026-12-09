using ACLPlugins.Core.Framework;
using Microsoft.Extensions.DependencyInjection;

namespace ACLPlugins.Data
{
    public class UnitOfWorkManager : IUnitOfWorkManager
    {
        private readonly IServiceProvider _serviceProvider;

        public UnitOfWorkManager(IServiceProvider serviceProvider)
            => _serviceProvider = serviceProvider;

        public async Task ExecuteTransactionAsync(Func<Task> action, params Type[] entityTypes)
        {
            await using var scope = await BeginScopeAsync(entityTypes);
            await action();
            await scope.CommitAsync();
        }

        // Deliberately synchronous entry: AsyncLocal changes in an async callee do not
        // flow back to the caller that will perform the transactional work.
        public Task<ITransactionScope> BeginScopeAsync(params Type[] entityTypes)
        {
            var loader = _serviceProvider.GetService<IEntityLazyLoader>();
            var context = loader == null ? null : EntityRuntime.UseLazyLoader(loader);
            return BeginCoreAsync(entityTypes, context);
        }

        private async Task<ITransactionScope> BeginCoreAsync(Type[] entityTypes, IDisposable? context)
        {
            var uows = new List<IUnitOfWork>();
            var scope = new TransactionScopeWrapper(uows, context);
            try
            {
                foreach (var type in (entityTypes ?? Array.Empty<Type>()).Distinct())
                {
                    var uow = (IUnitOfWork)_serviceProvider.GetRequiredService(typeof(IUnitOfWork<>).MakeGenericType(type));
                    // Scoped UoW services cannot themselves be per-operation ownership handles.
                    if (uow is IUnitOfWorkParticipantFactory factory)
                        uow = factory.CreateParticipant();
                    await uow.BeginTransactionAsync();
                    uows.Add(uow);
                }
                return scope;
            }
            catch
            {
                await scope.DisposeAsync();
                throw;
            }
        }
    }
}
