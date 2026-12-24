# ADR-0002: LocalDB, мультиарендность и linq2db

- Статус: принято (технический спайк, шаг 3)
- Дата: 2026-09-18
- Контекст: миграция HomeBuh 2.0 на .NET (net8.0) + SQL Server LocalDB (SQL Server 2025, 17.0.4025.3)

## 1. Рабочая строка подключения

Подключение к экземпляру LocalDB `MSSQLLocalDB` через `Microsoft.Data.SqlClient`
(пакет `Microsoft.Data.SqlClient` 7.1.0):

```
Server=(localdb)\MSSQLLocalDB;Integrated Security=true;TrustServerCertificate=true
```

Подключение к конкретной базе:

```
Server=(localdb)\MSSQLLocalDB;Database=HB_Spike;Integrated Security=true;TrustServerCertificate=true
```

Проверено в спайке `spikes/LocalDbSpike`:

- `CREATE DATABASE` из `SqlConnection` к `(localdb)\MSSQLLocalDB` выполняется успешно;
- `SELECT DB_ID('HB_Spike')` вернул `5` (непустое значение);
- `SELECT @@VERSION` через linq2db вернул `Microsoft SQL Server 2025 (RTM-CU3) (KB5077896) - 17.0.4025.3 ... Express Edition (64-bit)`.

Замечание: `TrustServerCertificate=true` добавлен на всякий случай, чтобы исключить
ошибки TLS при включённом по умолчанию шифровании в новых версиях провайдера.
Для LocalDB шифрование фактически не требуется, но флаг безвреден.

## 2. Подход к выбору провайдера/версии linq2db для SQL Server 2025

В `linq2db` 6.5.0 присутствует значение перечисления `SqlServerVersion.v2025`
(диалект "SQL Server 2025"), а также `SqlServerVersion.AutoDetect`. Соответственно,
отдельной «обходной» настройки не требуется — SQL Server 2025 поддерживается нативно.

Рабочий способ получения провайдера:

```csharp
var provider = SqlServerTools.GetDataProvider(
    SqlServerVersion.v2025,
    SqlServerProvider.MicrosoftDataSqlClient);
```

- `provider.Name` в рантайме равен `"SqlServer.2025"` — подтверждает, что выбран
  именно диалект 2025.
- `SqlServerProvider.MicrosoftDataSqlClient` явно указывает использовать
  `Microsoft.Data.SqlClient` (а не устаревший `System.Data.SqlClient`). Значение
  `SqlServerProvider.AutoDetect` выбирает `MicrosoftDataSqlClient`, если сборка
  `Microsoft.Data.SqlClient` развёрнута вместе с приложением.

Создание подключения (современный, не устаревший API `DataOptions`):

```csharp
var db = new DataConnection(new DataOptions()
    .UseConnectionString(provider, connectionString));
```

Альтернативно можно использовать `DataOptions().UseSqlServer(connectionString, SqlServerVersion.v2025, SqlServerProvider.MicrosoftDataSqlClient)`.

Вывод: для SQL Server 2025 следует использовать `SqlServerVersion.v2025`
(либо `AutoDetect`), провайдер — `SqlServerProvider.MicrosoftDataSqlClient`.

## 3. Поведение CREATE DATABASE с путями файлов

Работает вставка `CREATE DATABASE [HB_Spike] ON PRIMARY (NAME = N'HB_Spike', FILENAME = N'<путь>\HB_Spike.mdf') LOG ON (NAME = N'HB_Spike_log', FILENAME = N'<путь>\HB_Spike_log.ldf')`.

- Файлы данных и журнала создаются ровно по указанным путям
  (`C:\Users\saraff\AppData\Local\Temp\kilo\hb-spike\HB_Spike.mdf` / `.ldf`).
- Каталог назначения должен существовать до выполнения `CREATE DATABASE`;
  LocalDB его не создаёт автоматически (в спайке создаётся через `Directory.CreateDirectory`).
- Права на запись в `%LOCALAPPDATA%\Temp\kilo` у текущего пользователя есть.

Замечание по мультиарендности: при создании БД на одного арендатора (см. раздел 6)
файлы следует размещать в отдельном каталоге на арендатора, чтобы было проще
удалять/бэкапить по арендаторам.

## 4. Рабочий способ маппинга и CRUD

Использован атрибутный маппинг (`LinqToDB.Mapping`):

```csharp
[Table("Accounts")]
public sealed class Account
{
    [PrimaryKey, Identity] public int Id { get; set; }
    [Column, NotNull]    public string Name { get; set; } = "";
}
```

CRUD через `DataConnection` (методы-расширения `DataExtensions`, пространство имён `LinqToDB`):

```csharp
db.CreateTable<Account>();                       // CREATE TABLE с IDENTITY
int id = db.Insert(new Account { Name = "Основной счёт" });  // возвращает сгенерированный Id
var rows = db.GetTable<Account>().ToList();      // SELECT
```

Проверено: таблица создана, вставка вернула `Id = 1`, обратное чтение вернуло
строку `Id=1, Name=Основной счёт` (кириллица сохраняется корректно).

Замечание: конструктор `new DataConnection(IDataProvider, string)` помечен устаревшим
(`CS0618`, запланирован к удалению в v7) — следует использовать `DataOptions().UseConnectionString(...)`.

## 5. Замечания по очистке

- `DROP DATABASE` выполняется, но перед удалением надёжнее перевести БД в
  single-user с откатом активных соединений:

  ```sql
  ALTER DATABASE [HB_Spike] SET SINGLE_USER WITH ROLLBACK IMMEDIATE;
  DROP DATABASE [HB_Spike];
  ```

  Это позволяет удалять БД даже при наличии открытых подключений (например, если
  linq2db не закрыл соединение до удаления). В спайке `SqlConnection`/`DataConnection`
  оборачиваются в `using`, поэтому обычного `DROP DATABASE` было бы достаточно,
  но `SINGLE_USER WITH ROLLBACK IMMEDIATE` делает очистку устойчивой.

- После `DROP DATABASE` файлы `.mdf`/`.ldf` автоматически удаляются SQL Server'ом;
  в спайке дополнительно выполняется `File.Delete` как страховка, и проверка показала,
  что каталог `hb-spike` пуст, а `SELECT DB_ID('HB_Spike')` возвращает `NULL`.

## 6. Выводы и рекомендации

1. Локальная связка «LocalDB (SQL Server 2025) + `Microsoft.Data.SqlClient` + `linq2db`» работает.
2. Рекомендуемая модель мультиарендности — **одна LocalDB-база на табличное
   пространство (арендатора)**: каждая БД создаётся по аналогии с `HB_Spike` со
   своими файлами в каталоге арендатора, что даёт изоляцию, простой бэкап/перенос
   и независимое удаление.
3. Удаление арендатора = `DROP DATABASE` (с `SINGLE_USER WITH ROLLBACK IMMEDIATE`)
   + удаление каталога с файлами.
4. Для подключения к БД арендатора использовать `SqlServerVersion.v2025` +
   `SqlServerProvider.MicrosoftDataSqlClient`, создавать подключения через
   `DataOptions().UseConnectionString(...)`.
5. Для работы с сущностями использовать атрибутный (или fluent) маппинг
   `LinqToDB.Mapping` и методы `CreateTable<T>()` / `Insert()` / `GetTable<T>()`.

## Блокеры / технические замечания

- На машине установлен только рантайм .NET 10 (SDK 10.0.400); целевой фреймворк
  спайка — `net8.0`. Чтобы запустить net8.0-приложение без установленного
  рантайма 8.0, в csproj добавлено `<RollForward>Major</RollForward>` (позволяет
  выполниться на рантайме 10.0.11). На целевых машинах, где рантайм .NET 8
  установлен, этот флаг не требуется, но и не мешает.
