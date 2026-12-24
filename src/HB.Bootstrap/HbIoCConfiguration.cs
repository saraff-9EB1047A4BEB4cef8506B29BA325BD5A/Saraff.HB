#nullable disable

using System.ComponentModel;
using HB.Abstracts;
using IoC = Saraff.IoC;

namespace HB.Bootstrap
{
    public sealed class HbIoCConfiguration : Component, IoC.IConfiguration
    {
        public Type BindServiceAttributeType => typeof(HbBindServiceAttribute);

        public IoC.BindServiceCallback BindServiceCallback => (attribute, callback) =>
        {
            if (attribute is HbBindServiceAttribute bind)
            {
                callback(bind.Service, bind.ObjectType);
            }
        };

        public Type ServiceRequiredAttributeType => typeof(HbServiceRequiredAttribute);

        public Type ContextBinderType => typeof(HbContextBinder<,>);

        public Type ProxyRequiredAttributeType => typeof(HbProxyRequiredAttribute);

        public Type ListenerType => typeof(IHbListener);

        public IoC.InvokingCallback InvokingCallback =>
            (listener, method, instance, parameters) => ToResult((listener as IHbListener)?.OnInvoking(method, instance, parameters));

        public IoC.InvokedCallback InvokedCallback =>
            (listener, method, instance, result) => ToResult((listener as IHbListener)?.OnInvoked(method, instance, result));

        public IoC.CatchCallback CatchCallback =>
            (listener, method, instance, ex) => ToResult((listener as IHbListener)?.OnCatch(method, instance, ex));

        public Type LazyCallbackType => typeof(IoC.Lazy<>);

        private static IoC.InvocationResult ToResult(HbInvocationResult? result)
        {
            return result is { Handled: true } handled
                ? IoC.InvocationResult.FromResult(handled.Value)
                : IoC.InvocationResult.NotHandled;
        }
    }
}
