using System.Reflection;
using His.SharedKernel;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace His.Application;

/// <summary>Một use case: command làm thay đổi trạng thái, query chỉ đọc.</summary>
public interface IRequest<TResult>;

public interface IRequestHandler<in TRequest, TResult> where TRequest : IRequest<TResult>
{
    Task<TResult> HandleAsync(TRequest request, CancellationToken ct);
}

public interface IDispatcher
{
    Task<TResult> SendAsync<TResult>(IRequest<TResult> request, CancellationToken ct = default);
}

internal sealed class Dispatcher(IServiceProvider services) : IDispatcher
{
    public Task<TResult> SendAsync<TResult>(IRequest<TResult> request, CancellationToken ct)
    {
        var wrapper = (Invoker<TResult>)Activator.CreateInstance(
            typeof(Invoker<,>).MakeGenericType(request.GetType(), typeof(TResult)))!;
        return wrapper.InvokeAsync(services, request, ct);
    }

    private abstract class Invoker<TResult>
    {
        public abstract Task<TResult> InvokeAsync(IServiceProvider sp, object request, CancellationToken ct);
    }

    private sealed class Invoker<TRequest, TResult> : Invoker<TResult> where TRequest : IRequest<TResult>
    {
        public override Task<TResult> InvokeAsync(IServiceProvider sp, object request, CancellationToken ct) =>
            sp.GetRequiredService<IRequestHandler<TRequest, TResult>>().HandleAsync((TRequest)request, ct);
    }
}

public static class ApplicationRegistration
{
    private static readonly Type[] HandlerTypes =
        [typeof(IRequestHandler<,>), typeof(IDomainEventHandler<>), typeof(IIntegrationEventHandler<>)];

    /// <summary>Đăng ký dispatcher và mọi handler trong assembly.</summary>
    public static IServiceCollection AddHandlersFrom(this IServiceCollection services, Assembly assembly)
    {
        services.TryAddScoped<IDispatcher, Dispatcher>();
        foreach (var type in assembly.GetTypes().Where(t => t is { IsClass: true, IsAbstract: false }))
            foreach (var contract in type.GetInterfaces()
                         .Where(i => i.IsGenericType && HandlerTypes.Contains(i.GetGenericTypeDefinition())))
                services.AddScoped(contract, type);
        return services;
    }
}
