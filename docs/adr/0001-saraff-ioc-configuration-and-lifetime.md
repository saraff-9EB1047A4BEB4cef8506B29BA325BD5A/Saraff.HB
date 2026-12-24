# 0001 — Конфигурация, lifetime и перехват в Saraff.IoC 1.0.15.745

- **Статус:** Принято (результат технического спайка, Step 2); уточнено ADR-0029 (Saraff.IoC 2.0.0: перехват `IListener` работает, ограничения разделов 5–6 относятся к 1.0.15.745)
- **Дата:** 2026-09-18
- **Контекст:** миграция «HomeBuh 2.0» на .NET; оценка поведения библиотеки `Saraff.IoC` версии `1.0.15.745` при потреблении из `net8.0` (сборка библиотеки `netstandard2.0`).
- **Источник проверки:** исполняемый проект `spikes/SaraffIoCSpike` (консольное приложение `net8.0`), прогон `dotnet run --project spikes/SaraffIoCSpike` — 21 проверка PASS / 0 FAIL.

## 1. Подтверждённая настройка `IoC.IConfiguration`

Пользовательская конфигурация работает. Для её активации необходимо:

1. Реализовать интерфейс `Saraff.IoC.IConfiguration` классом, **производным от `System.ComponentModel.Component`**.
2. Зарегистрировать его через `container.Bind<IConfiguration, MyConfiguration>()` **до** вызова `Load(assembly)` (иначе `Load` будет использовать встроенные атрибуты по умолчанию).
3. Вызвать `container.Load(assembly)`, который читает атрибуты уровня сборки типа, заданного в `BindServiceAttributeType`.

Проверено: `[assembly: MyBindService(typeof(IFoo), typeof(Foo))]` после `Load` регистрирует сервис, и резолв `typeof(IFoo)` возвращает экземпляр `Foo`.

Рабочий шаблон конфигурации (без комментариев, как в спайке):

```csharp
public sealed class MyConfiguration : Component, IoC.IConfiguration
{
    public Type BindServiceAttributeType => typeof(MyBindServiceAttribute);
    public IoC.BindServiceCallback BindServiceCallback => (attribute, callback) =>
    {
        if (attribute is MyBindServiceAttribute a)
            callback(a.Service, a.ObjectType);
    };
    public Type ServiceRequiredAttributeType => typeof(MyServiceRequiredAttribute);
    public Type ContextBinderType => typeof(MyContextBinder<,>);
    public Type ProxyRequiredAttributeType => typeof(MyProxyRequiredAttribute);
    public Type ListenerType => typeof(IMyListener);
    public IoC.InvokingCallback InvokingCallback =>
        (listener, method, instance, parameters) => (listener as IMyListener)?.OnInvoking(method, instance, parameters);
    public IoC.InvokedCallback InvokedCallback =>
        (listener, method, instance, result) => (listener as IMyListener)?.OnInvoked(method, instance, result);
    public IoC.CatchCallback CatchCallback =>
        (listener, method, instance, ex) => (listener as IMyListener)?.OnCatch(method, instance, ex);
    public Type LazyCallbackType => typeof(IoC.Lazy<>);
}
```

> Важно: корневое пространство имён пакета — `Saraff.IoC`, а не `IoC`. В примерах вики используется префикс `IoC.` как алиас (`using IoC = Saraff.IoC;`).

## 2. Точные сигнатуры API

Интерфейс `Saraff.IoC.IConfiguration` (10 свойств, все «только для чтения»):

```csharp
public interface IConfiguration
{
    Type BindServiceAttributeType { get; }
    BindServiceCallback BindServiceCallback { get; }
    Type ServiceRequiredAttributeType { get; }
    Type ContextBinderType { get; }
    Type ProxyRequiredAttributeType { get; }
    Type ListenerType { get; }
    InvokingCallback InvokingCallback { get; }
    InvokedCallback InvokedCallback { get; }
    CatchCallback CatchCallback { get; }
    Type LazyCallbackType { get; }
}
```

Делегаты (точные сигнатуры, подтверждены рефлексией над `Saraff.IoC.dll` 1.0.15.745):

```csharp
public delegate void BindServiceCallback(Attribute attribute, BindServiceCallbackCore callback);
public delegate void BindServiceCallbackCore(Type service, Type objectType);
public delegate object InvokingCallback(object listener, MethodBase method, object instance, object[] parameters);
public delegate object InvokedCallback(object listener, MethodBase method, object instance, object result);
public delegate Exception CatchCallback(object listener, MethodBase method, object instance, Exception ex);
public delegate T Lazy<T>() where T : class;
```

Маркерные интерфейсы:

```csharp
public interface IContextBinder<TService, TContext> { }
public interface IListener
{
    object OnInvoking(MethodBase method, object instance, object[] parameters);
    object OnInvoked(MethodBase method, object instance, object result);
    Exception OnCatch(MethodBase method, object instance, Exception ex);
}
```

Публичные члены `Saraff.IoC.ServiceContainer`:

```csharp
public sealed class ServiceContainer : ComponentModel.Container, IServiceProvider
{
    public ServiceContainer Parent { get; }
    public ServiceContainer CreateNestedContainer();
    public void Load(Assembly assembly);
    public void Bind(Type service, Type obj);
    public void Bind<TService, T>();
    public void Bind(Type service, object obj);
    public void Bind<TService>(object obj);
    public T CreateInstance<T>(params CtorCallback[] args) where T : class;
    public object CreateInstance(Type type, params CtorCallback[] args);
    // публичный резолв — только через IServiceProvider.GetService(Type)
}
```

Атрибуты по умолчанию (если конфигурация не задана): `BindServiceAttribute`, `ServiceRequiredAttribute`, `ProxyRequiredAttribute`. `Lazy<T>` — делегат `public delegate T Lazy<T>() where T : class;` (не путать с `System.Lazy<T>`).

## 3. Наблюдаемая семантика lifetime/disposal

- **`Bind<TService, TImpl>()` даёт ОДИН общий (singleton) экземпляр**, а не новый на каждый резолв. Проверено: два последовательных резолва `IFoo` вернули одинаковый hash / одинаковую ссылку (`ReferenceEquals == true`). Экземпляр кэшируется во внутреннем словаре `_instances` контейнера, ключ — тип сервиса.
- **`Bind<TService>(instance)`** (и `Bind(Type, object)`) регистрирует ровно переданный экземпляр; резолв возвращает его же (`ReferenceEquals == true`).
- Транзиентного (per-resolve) поведения через `Bind` **нет**; для создания нового экземпляра с внедрением зависимостей используется `CreateInstance<T>()`/`CreateInstance(Type, ...)` (не кэширует результат).
- **Резолв** выполняется через `((IServiceProvider)container).GetService(type)`. Ленивое создание: экземпляр создаётся при первом резолве.
- **`IoC.Lazy<T>`** (делегат) внедряется отложенно: в конструктор/свойство передаётся делегат, при вызове которого происходит резолв. Проверено: `consumer.LazyFoo()` возвращает тот же singleton, что и прямой резолв `IFoo`.
- **Constructor injection** — через атрибут `[MyServiceRequired]` на конструкторе; резолв параметров по типу (интерфейс — через привязку, `IoC.Lazy<T>` — отложенно, конкретный класс — `CreateInstance`).
- **Вложенные контейнеры** (`CreateNestedContainer()`): резолв из вложенного контейнера для сервиса, привязанного в корне, возвращает **тот же корневой экземпляр** (fallback `Parent?.GetService`). Сервис, привязанный во вложенном контейнере, живёт и кэшируется в нём.
- **Disposal вложенного контейнера**: при `nested.Dispose()` уничтожаются только `Component`-сервисы, созданные/зарегистрированные в этом вложенном контейнере. Корневые сервисы **не** уничтожаются и остаются резолвимыми. При `Dispose` корневого контейнера уничтожаются все его `Component`-сервисы (в т.ч. вложенные контейнеры, которые корень держит в списке).

## 4. Требование базового класса `Component`

- `Bind(Type service, Type obj)` **требует**, чтобы тип реализации реализовывал `System.ComponentModel.IComponent` (т.е. был производным от `Component`). Иначе выбрасывается `InvalidOperationException`:
  `Тип "..." не является производным от "System.ComponentModel.IComponent".`
- Проверено на обычном классе `NonComponentService : INonComponentService` — и `Bind<INonComponentService, NonComponentService>()`, и `Bind<INonComponentService>(instance)` отклоняются.
- Следствие: **управляться/утилизироваться контейнером могут только `Component`-производные сервисы** — они попадают в коллекцию `Components` контейнера (`this.Add(component)`) и уничтожаются при `Dispose`. Не-`Component` типы зарегистрировать через `Bind` нельзя вовсе.
- Проверено: `Component`-производный сервис (`Foo`) после `container.Dispose()` получил `Dispose` (флаг `IsDisposed == true`).
- Конфигурация (`IConfiguration`) и listener (`IListener`/`IMyListener`) также должны быть `Component`-производными, поскольку регистрируются через `Bind`.

## 5. Перехват listener

Перехват (`[MyProxyRequired]` + привязка `IMyListener`) в версии **1.0.15.745 на .NET 8 (сборка netstandard2.0) НЕ РАБОТАЕТ** — это подтверждённый дефект, а не ошибка конфигурации. Proxy создаётся через `System.Reflection.DispatchProxy`, и путь netstandard2.0 содержит два независимых дефекта:

1. **Не-обобщённый сервисный интерфейс.** В `ServiceContainer._AddInstance` (ветка `NETSTANDARD2_0`) вызывается `service.GetGenericTypeDefinition()` без проверки `IsGenericType`:
   ```csharp
   new _InstanceProxy { Container = this, Instance = instance }
       .GetTransparentProxy(service.GetGenericTypeDefinition() == this.ContextBinder
           ? service.GetGenericArguments()[0]
           : service)
   ```
   Для обычного интерфейса `IProxyService` это даёт `InvalidOperationException: This operation is only valid on generic types.`

2. **Обобщённый сервисный интерфейс.** Даже когда первый дефект обходится (обобщённый интерфейс, у которого `GetGenericTypeDefinition()` допустим), в `ServiceContainer._InstanceProxy.GetTransparentProxy` используется неоднозначный вызов:
   ```csharp
   typeof(DispatchProxy).GetMethod(nameof(DispatchProxy.Create),
       BindingFlags.Static | BindingFlags.Public)
   ```
   В современном .NET у `DispatchProxy` два открытых статических метода `Create` (`Create<T,TProxy>()` и `Create(Type, Type)`), поэтому `GetMethod(...)` даёт `AmbiguousMatchException: Ambiguous match found for 'System.Reflection.DispatchProxy T Create[T,TProxy]()'.`

- Для **не-проксированного** класса (`[MyProxyRequired]` отсутствует) сервис резолвится и работает штатно; listener-колбэки (`OnInvoking`/`OnInvoked`/`OnCatch`) при этом **не вызываются** (проверено).
- Вывод: в 1.0.15.745 на целевой платформе перехват вызовов (listener/proxy) практически непригоден. Использовать его в миграции нельзя без патча библиотеки или замены механизма перехвата.

## 6. Выводы и рекомендации для миграции

1. **Конфигурация** `IoC.IConfiguration` настраиваема и работает; порядок `Bind<IConfiguration, ...>()` → `Load(assembly)` обязателен. Класс конфигурации и все сервисы должны быть `Component`-производными.
2. **Lifetime — singleton по умолчанию.** `Bind<TService, TImpl>()` кэширует один экземпляр. Если легаси-код ожидает «новый экземпляр на каждый резолв», это поведение нужно учитывать (использовать `CreateInstance` или явно управлять временем жизни).
3. **Обязательный `Component`.** Любой регистрируемый сервис обязан наследовать `System.ComponentModel.Component`; иначе `Bind` бросает исключение. Это ограничение касается и конфигурации, и listener-классов.
4. **Disposal** — на основе `Component`/`Container`: вложенные контейнеры позволяют изолировать время жизни; корневые привязки переживают dispose вложенного контейнера.
5. **Перехват (listener/proxy) — блокер.** Не полагаться на `[ProxyRequired]`/listener в версии 1.0.15.745 на .NET 8: он падает (`InvalidOperationException` для не-обобщённых интерфейсов, `AmbiguousMatchException` для обобщённых). Для миграции требуется либо патч/форк библиотеки (исправить `_AddInstance` и `_InstanceProxy.GetTransparentProxy`), либо иной механизм перехвата.
6. **Окружение сборки.** Так как SDK только .NET 10, а целевая платформа спайка `net8.0`, для запуска добавлен `<RollForward>LatestMajor</RollForward>` (исполнение net8.0-приложения на установленном рантайме 10.0.11). На продуктивную сборку это ограничение не переносится.
