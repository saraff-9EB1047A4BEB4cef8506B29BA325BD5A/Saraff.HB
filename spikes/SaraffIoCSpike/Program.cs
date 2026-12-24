using System;
using System.ComponentModel;
using System.Reflection;
using IoC = Saraff.IoC;

[assembly: SaraffIoCSpike.MyBindService(typeof(SaraffIoCSpike.IFoo), typeof(SaraffIoCSpike.Foo))]
[assembly: SaraffIoCSpike.MyBindService(typeof(SaraffIoCSpike.IConsumer), typeof(SaraffIoCSpike.Consumer))]
[assembly: SaraffIoCSpike.MyBindService(typeof(SaraffIoCSpike.IProxyService), typeof(SaraffIoCSpike.ProxyService))]
[assembly: SaraffIoCSpike.MyBindService(typeof(SaraffIoCSpike.IPlainService), typeof(SaraffIoCSpike.PlainService))]
[assembly: SaraffIoCSpike.MyBindService(typeof(SaraffIoCSpike.IRootService), typeof(SaraffIoCSpike.RootService))]
[assembly: SaraffIoCSpike.MyBindService(typeof(SaraffIoCSpike.IMyListener), typeof(SaraffIoCSpike.MyListener))]

namespace SaraffIoCSpike
{
    [AttributeUsage(AttributeTargets.Assembly, AllowMultiple = true)]
    public sealed class MyBindServiceAttribute : Attribute
    {
        public MyBindServiceAttribute(Type service, Type objectType)
        {
            Service = service;
            ObjectType = objectType;
        }

        public Type Service { get; }

        public Type ObjectType { get; }
    }

    [AttributeUsage(AttributeTargets.Constructor | AttributeTargets.Property | AttributeTargets.Parameter)]
    public sealed class MyServiceRequiredAttribute : Attribute
    {
    }

    [AttributeUsage(AttributeTargets.Class)]
    public sealed class MyProxyRequiredAttribute : Attribute
    {
    }

    public interface MyContextBinder<TService, TContext>
    {
    }

    public interface IMyListener
    {
        IoC.InvocationResult OnInvoking(MethodBase method, object instance, object[] parameters);

        IoC.InvocationResult OnInvoked(MethodBase method, object instance, object result);

        IoC.InvocationResult OnCatch(MethodBase method, object instance, Exception ex);
    }

    public sealed class MyListener : Component, IMyListener
    {
        public int InvokingCount { get; private set; }

        public int InvokedCount { get; private set; }

        public int CatchCount { get; private set; }

        public string LastMethod { get; private set; }

        public Func<MethodBase, object, object[], IoC.InvocationResult> InvokingHandler { get; set; }

        public IoC.InvocationResult OnInvoking(MethodBase method, object instance, object[] parameters)
        {
            InvokingCount++;
            LastMethod = method.Name;
            return InvokingHandler?.Invoke(method, instance, parameters) ?? IoC.InvocationResult.NotHandled;
        }

        public IoC.InvocationResult OnInvoked(MethodBase method, object instance, object result)
        {
            InvokedCount++;
            LastMethod = method.Name;
            return IoC.InvocationResult.NotHandled;
        }

        public IoC.InvocationResult OnCatch(MethodBase method, object instance, Exception ex)
        {
            CatchCount++;
            LastMethod = method.Name;
            return IoC.InvocationResult.NotHandled;
        }
    }

    public sealed class MyConfiguration : Component, IoC.IConfiguration
    {
        public Type BindServiceAttributeType => typeof(MyBindServiceAttribute);

        public IoC.BindServiceCallback BindServiceCallback => (attribute, callback) =>
        {
            if (attribute is MyBindServiceAttribute a)
            {
                callback(a.Service, a.ObjectType);
            }
        };

        public Type ServiceRequiredAttributeType => typeof(MyServiceRequiredAttribute);

        public Type ContextBinderType => typeof(MyContextBinder<,>);

        public Type ProxyRequiredAttributeType => typeof(MyProxyRequiredAttribute);

        public Type ListenerType => typeof(IMyListener);

        public IoC.InvokingCallback InvokingCallback =>
            (listener, method, instance, parameters) => (listener as IMyListener)?.OnInvoking(method, instance, parameters) ?? IoC.InvocationResult.NotHandled;

        public IoC.InvokedCallback InvokedCallback =>
            (listener, method, instance, result) => (listener as IMyListener)?.OnInvoked(method, instance, result) ?? IoC.InvocationResult.NotHandled;

        public IoC.CatchCallback CatchCallback =>
            (listener, method, instance, ex) => (listener as IMyListener)?.OnCatch(method, instance, ex) ?? IoC.InvocationResult.NotHandled;

        public Type LazyCallbackType => typeof(IoC.Lazy<>);
    }

    public interface IFoo
    {
    }

    public sealed class Foo : Component, IFoo
    {
        public bool IsDisposed { get; private set; }

        protected override void Dispose(bool disposing)
        {
            IsDisposed = true;
            base.Dispose(disposing);
        }
    }

    public interface IConsumer
    {
        IFoo InjectedFoo { get; }

        IoC.Lazy<IFoo> LazyFoo { get; }
    }

    public sealed class Consumer : Component, IConsumer
    {
        [MyServiceRequired]
        public Consumer(IFoo foo, IoC.Lazy<IFoo> lazyFoo)
        {
            InjectedFoo = foo;
            LazyFoo = lazyFoo;
        }

        public IFoo InjectedFoo { get; }

        public IoC.Lazy<IFoo> LazyFoo { get; }
    }

    public interface IInstanceService
    {
    }

    public sealed class InstanceService : Component, IInstanceService
    {
    }

    public interface IProxyService
    {
        string Echo(string value);

        string ThrowError();
    }

    [MyProxyRequired]
    public sealed class ProxyService : Component, IProxyService
    {
        public string Echo(string value) => "echo:" + value;

        public string ThrowError() => throw new InvalidOperationException("boom");
    }

    public interface IPlainService
    {
        string Hello();
    }

    public sealed class PlainService : Component, IPlainService
    {
        public string Hello() => "hello";
    }

    public interface IRootService
    {
    }

    public sealed class RootService : Component, IRootService
    {
        public bool IsDisposed { get; private set; }

        protected override void Dispose(bool disposing)
        {
            IsDisposed = true;
            base.Dispose(disposing);
        }
    }

    public interface INestedService
    {
    }

    public sealed class NestedService : Component, INestedService
    {
        public bool IsDisposed { get; private set; }

        protected override void Dispose(bool disposing)
        {
            IsDisposed = true;
            base.Dispose(disposing);
        }
    }

    public interface IGenericProxyService<T>
    {
        string Format(T value);

        string Boom();
    }

    [MyProxyRequired]
    public sealed class GenericProxyService<T> : Component, IGenericProxyService<T>
    {
        public string Format(T value) => "fmt:" + value;

        public string Boom() => throw new InvalidOperationException("generic boom");
    }

    public interface INonComponentService
    {
    }

    public sealed class NonComponentService : INonComponentService
    {
    }

    public static class Program
    {
        private static int _pass;

        private static int _fail;

        public static int Main()
        {
            DumpApi();

            var asm = typeof(Program).Assembly;

            TestA_ConfigurationAndLoad(asm);
            TestB_ConstructorAndLazy(asm);
            TestC_Nested(asm);
            TestD_Lifetime(asm);
            TestE_Listener(asm);
            TestF_ComponentRequirement(asm);

            Console.WriteLine();
            Console.WriteLine("RESULT: " + _pass + " PASS, " + _fail + " FAIL");
            return _fail == 0 ? 0 : 1;
        }

        private static void DumpApi()
        {
            Console.WriteLine("=== Saraff.IoC.IConfiguration (aggregate interfaces) ===");
            foreach (var t in typeof(IoC.IConfiguration).GetInterfaces())
            {
                Console.WriteLine("  " + t.Name);
                foreach (var p in t.GetProperties())
                {
                    Console.WriteLine("    " + p.PropertyType.FullName + " " + p.Name + " { get; }");
                }
            }

            Console.WriteLine("=== Saraff.IoC delegate signatures ===");
            Console.WriteLine("  " + typeof(IoC.BindServiceCallback).GetMethod("Invoke"));
            Console.WriteLine("  " + typeof(IoC.BindServiceCallbackCore).GetMethod("Invoke"));
            Console.WriteLine("  " + typeof(IoC.InvokingCallback).GetMethod("Invoke"));
            Console.WriteLine("  " + typeof(IoC.InvokedCallback).GetMethod("Invoke"));
            Console.WriteLine("  " + typeof(IoC.CatchCallback).GetMethod("Invoke"));
            Console.WriteLine("  " + typeof(IoC.Lazy<>).GetMethod("Invoke"));
            Console.WriteLine();
        }

        private static void Check(bool condition, string name)
        {
            if (condition)
            {
                _pass++;
                Console.WriteLine("PASS: " + name);
            }
            else
            {
                _fail++;
                Console.WriteLine("FAIL: " + name);
            }
        }

        private static object Resolve(IoC.ServiceContainer container, Type serviceType)
        {
            return ((IServiceProvider)container).GetService(serviceType);
        }

        private static void TestA_ConfigurationAndLoad(Assembly asm)
        {
            using (var root = new IoC.ServiceContainer())
            {
                root.Bind<IoC.IConfiguration, MyConfiguration>();
                root.Load(asm);

                var foo = Resolve(root, typeof(IFoo));
                Check(foo is Foo, "a) custom IConfiguration + Load registers IFoo -> Foo via [assembly: MyBindService]");
            }
        }

        private static void TestB_ConstructorAndLazy(Assembly asm)
        {
            using (var root = new IoC.ServiceContainer())
            {
                root.Bind<IoC.IConfiguration, MyConfiguration>();
                root.Load(asm);

                var foo = Resolve(root, typeof(IFoo)) as IFoo;
                var consumer = Resolve(root, typeof(IConsumer)) as IConsumer;

                Check(consumer != null, "b) IConsumer resolved via constructor injection");
                Check(ReferenceEquals(consumer.InjectedFoo, foo), "b) [MyServiceRequired] ctor injects the same IFoo singleton");
                Check(consumer.LazyFoo != null, "b) IoC.Lazy<IFoo> is provided to constructor");
                Check(ReferenceEquals(consumer.LazyFoo(), foo), "b) IoC.Lazy<IFoo>() resolves the same IFoo singleton");
            }
        }

        private static void TestC_Nested(Assembly asm)
        {
            using (var root = new IoC.ServiceContainer())
            {
                root.Bind<IoC.IConfiguration, MyConfiguration>();
                root.Load(asm);

                var rootSvc = Resolve(root, typeof(IRootService)) as RootService;
                Check(rootSvc != null, "c) IRootService resolved from root");

                var nested = root.CreateNestedContainer();
                nested.Bind<INestedService, NestedService>();

                var rootFromNested = Resolve(nested, typeof(IRootService)) as RootService;
                Check(ReferenceEquals(rootFromNested, rootSvc), "c) nested resolves root-bound service as the same root instance");

                var nestedSvc = Resolve(nested, typeof(INestedService)) as NestedService;
                Check(nestedSvc != null, "c) INestedService resolved from nested");

                nested.Dispose();
                Check(nestedSvc.IsDisposed, "c) disposing nested container disposes its Component service");
                Check(!rootSvc.IsDisposed, "c) root-bound Component service survives nested disposal");

                var again = Resolve(root, typeof(IRootService)) as RootService;
                Check(ReferenceEquals(again, rootSvc) && !rootSvc.IsDisposed, "c) root service still resolvable after nested disposal");
            }
        }

        private static void TestD_Lifetime(Assembly asm)
        {
            using (var root = new IoC.ServiceContainer())
            {
                root.Bind<IoC.IConfiguration, MyConfiguration>();
                root.Load(asm);

                var a = Resolve(root, typeof(IFoo)) as Foo;
                var b = Resolve(root, typeof(IFoo)) as Foo;
                Console.WriteLine("   INFO: IFoo first resolution hash=" + a.GetHashCode() + ", second resolution hash=" + b.GetHashCode());
                Check(ReferenceEquals(a, b), "d) Bind<IFoo,Foo>() yields a SINGLE shared instance (singleton semantics)");

                var inst = new InstanceService();
                root.Bind<IInstanceService>(inst);
                var r = Resolve(root, typeof(IInstanceService)) as IInstanceService;
                Check(ReferenceEquals(r, inst), "d) Bind<IInstanceService>(instance) returns exactly that instance");
            }
        }

        private static void TestE_Listener(Assembly asm)
        {
            using (var root = new IoC.ServiceContainer())
            {
                root.Bind<IoC.IConfiguration, MyConfiguration>();
                root.Load(asm);

                var listener = Resolve(root, typeof(IMyListener)) as MyListener;
                Check(listener != null, "e) IMyListener resolved");

                var nonGeneric = Resolve(root, typeof(IProxyService)) as IProxyService;
                Check(nonGeneric != null, "e) non-generic [MyProxyRequired] service resolved");
                int invoking = listener.InvokingCount;
                int invoked = listener.InvokedCount;
                Check(nonGeneric.Echo("a") == "echo:a", "e) proxied service method works");
                Check(listener.InvokingCount == invoking + 1 && listener.InvokedCount == invoked + 1,
                    "e) listener callbacks fire for a proxied service");

                listener.InvokingHandler = (method, instance, parameters) => IoC.InvocationResult.FromResult("short");
                Check(nonGeneric.Echo("a") == "short", "e) OnInvoking can short-circuit a proxied call");
                listener.InvokingHandler = null;

                Exception thrown = null;
                try
                {
                    nonGeneric.ThrowError();
                }
                catch (Exception ex)
                {
                    thrown = ex;
                }

                Check(thrown != null, "e) proxied service exception is propagated");

                root.Bind(typeof(IGenericProxyService<string>), typeof(GenericProxyService<string>));
                var generic = Resolve(root, typeof(IGenericProxyService<string>)) as IGenericProxyService<string>;
                Check(generic != null, "e) generic [MyProxyRequired] service resolved");
                Check(generic?.Format("v") == "fmt:v", "e) generic proxied service method works");

                var plain = Resolve(root, typeof(IPlainService)) as IPlainService;
                int inv2 = listener.InvokingCount;
                int invk2 = listener.InvokedCount;
                int cat2 = listener.CatchCount;
                string h = plain.Hello();
                Check(h == "hello", "e) non-proxied service method works");
                Check(listener.InvokingCount == inv2 && listener.InvokedCount == invk2 && listener.CatchCount == cat2,
                    "e) listener does NOT fire for a non-proxied class");
            }
        }

        private static void TestF_ComponentRequirement(Assembly asm)
        {
            using (var root = new IoC.ServiceContainer())
            {
                root.Bind<IoC.IConfiguration, MyConfiguration>();
                root.Load(asm);

                bool threw = false;
                string msg = null;
                try
                {
                    root.Bind<INonComponentService, NonComponentService>();
                }
                catch (InvalidOperationException ex)
                {
                    threw = true;
                    msg = ex.Message;
                }

                Console.WriteLine("   INFO: Bind of non-Component impl threw: " + msg);
                Check(threw, "f) Bind<INonComponentService, NonComponentService>() throws InvalidOperationException");

                bool threw2 = false;
                try
                {
                    root.Bind<INonComponentService>(new NonComponentService());
                }
                catch (InvalidOperationException)
                {
                    threw2 = true;
                }

                Check(threw2, "f) Bind(instance) of non-Component impl is also rejected");
            }

            var disposable = new IoC.ServiceContainer();
            disposable.Bind<IoC.IConfiguration, MyConfiguration>();
            disposable.Load(asm);
            var foo = Resolve(disposable, typeof(IFoo)) as Foo;
            disposable.Dispose();
            Check(foo.IsDisposed, "f) Component-derived service is disposed when the container is disposed");
        }
    }
}
