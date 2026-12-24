# План: пункт меню «Изменить пароль» в главном окне HB.Client.Tree

## Цель

Дать любому вошедшему пользователю возможность самостоятельно сменить собственный пароль из главного окна `HB.Client.Tree`:

- в основном меню окна (`MenuStrip` в `TreeMainForm`) появляется пункт «Изменить пароль…»;
- пункт открывает диалог с текущим паролем, новым паролем и подтверждением;
- смена пароля проверяет текущий пароль и сохраняет новый PBKDF2-хеш в системной БД (`dbo.Subjects.PasswordHash`);
- работает в локальном режиме (`inproc`) и через HTTP-адаптер;
- после успешной смены контекст клиента использует новый пароль для ещё не открытых табличных пространств;
- покрывается тестами, `--selftest`, ADR и обновлением `PROJECT-OVERVIEW`.

Legacy-приложение `HB.Client` не изменяется (greenfield-strangler, ADR-0003): там уже есть `Файл → Изменить пароль`, который используется как образец UX.

## Текущее состояние (диагностика)

| Слой | Факт | Файл |
|---|---|---|
| Клиент | Главное окно имеет только меню «Вид → Тема»; пункта смены пароля нет. | `src/HB.Client.Tree/TreeMainForm.cs:31-52` |
| Клиент | Контекст хранит пароль в `readonly`-поле `_password` и использует его при ленивом `factory.Open(...)` для каждого нового табличного пространства. После смены пароля это поле нужно обновлять, иначе открытие ещё не закэшированного ТП упадёт с «Неверное имя пользователя или пароль». | `src/HB.Client.Tree/ComponentModel/TreeContracts.cs:50-84,90-100` |
| Клиент | Есть фабрика простых текстовых диалогов, включая `PromptPassword`, но нет диалога из трёх полей с подтверждением. | `src/HB.Client.Tree/Dialogs.cs:29-49` |
| Клиент | В `HbIcons` уже есть `PasswordReset` (KeyReset) для пункта «Сбросить пароль» в админ-дереве. | `src/HB.Client.Tree/ComponentModel/HbImageProvider.cs:58` |
| Application | `IAuthenticationService` умеет только `AuthenticateAsync`/`ResolveAsync`; смены пароля нет. `AuthenticationService` уже имеет `ISubjectRepository` и `IPasswordHasher`. | `src/HB.Application/IAuthenticationService.cs:5-10`, `src/HB.Application/AuthenticationService.cs:10-36` |
| Application | `IAuthenticationService` регистрируется как root-сервис системной БД. | `src/HB.Bootstrap/HbBootstrap.cs:23` |
| Data | `ISubjectRepository.UpdatePasswordAsync(int id, string passwordHash)` и реализация уже существуют (используются админским сбросом пароля). | `src/HB.Application/ISubjectRepository.cs:17`, `src/HB.Infrastructure.Data/Repositories/SubjectRepository.cs:60-66` |
| Bootstrap | `HbAdminService.ResetPasswordAsync` есть, но весь `HbAdminService` помечен `[HbRequiresRole("root")]` — для собственного пароля не подходит. | `src/HB.Bootstrap/HbAdminService.cs:12-14,193-196` |
| HTTP | Есть только `POST /api/auth/login` и root-эндпоинт `POST /api/admin/subjects/{id}/password`; эндпоинта смены собственного пароля нет. | `src/HB.Server/Program.cs:50-62,426-432`, `src/HB.Server/Requests.cs:14-17` |
| HTTP/Remote | `HbRemoteSessionFactory.GetSystemService` поддерживает только `IHbAdminService`; для `IAuthenticationService` сервиса нет. Фабрика не запоминает имя вошедшего пользователя. | `src/HB.Infrastructure.Remote/HbRemoteSessionFactory.cs:49-73` |
| Legacy | Диалог `ChangePassw`: поля «Пароль», «Новый пароль», «Подтверждение»; проверка совпадения нового пароля и подтверждения; при ошибке — сообщение. Пункт находится в `Файл → Изменить пароль`; после успеха показывается «Пароль изменен». | `HB.Client/Forms/ChangePassw.cs:30-50`, `HB.Client/Forms/ChangePassw.Designer.cs:104-149`, `HB.Client/Forms/MainWindow.cs:403-413` |
| Legacy-ядро | `ChangePassword(oldPassw, newPassw)` проверяет старый пароль и обновляет хеш пользователя. | `HB.ServerSideComponents/Connection/HBConnection.cs`, `HB.ServerSideComponents/Security/HBUserCollection.cs` (`ChangePassw(name, oldPassw, newPassw)`) |
| Тесты | `ThemeSmokeTests` жёстко проверяет, что `menu.Items[0]` — это меню «Вид»; после добавления меню «Файл» тест нужно актуализировать. | `tests/HB.Client.Tree.Tests/ThemeSmokeTests.cs:254-259` |
| Тесты | Список форм, создаваемых в тёмной теме, перечислен явно — новый диалог нужно добавить в этот список. | `tests/HB.Client.Tree.Tests/ThemeSmokeTests.cs:202-216` |

## Область изменений (scope)

**Входит:**

- новое верхнеуровневое меню «Файл» с пунктом «Изменить пароль…» в `TreeMainForm`;
- диалог `ChangePasswordDialog` (текущий пароль / новый пароль / подтверждение) с валидацией;
- метод `IAuthenticationService.ChangePasswordAsync(userName, currentPassword, newPassword)` и его реализация через существующие `ISubjectRepository`/`IPbkdf2PasswordHasher`;
- HTTP-эндпоинт `POST /api/auth/change-password` (только для аутентифицированного пользователя, имя берётся из JWT);
- remote-реализация `IAuthenticationService` для смены пароля через HTTP;
- обновление пароля в `HbTreeContext` после успешной смены;
- тесты `HB.Bootstrap.Tests`, `HB.Server.Tests`, `HB.Client.Tree.Tests`, расширение `--selftest`, ADR и `PROJECT-OVERVIEW`.

**Не входит:**

- требования к сложности/длине пароля, история паролей и срок действия;
- принудительная смена пароля при первом входе;
- отзыв активных сессий и JWT-токенов после смены пароля (в проекте нет механизма отзыва);
- восстановление/сброс забытого пароля без входа (остаётся у администратора через «Сбросить пароль»);
- двухфакторная аутентификация;
- изменение legacy-приложения `HB.Client` и legacy-ядра;
- изменение схемы БД.

## Ключевые решения

### 1. Размещение пункта в меню

- В `TreeMainForm` добавить верхнеуровневое меню **«Файл»** первым пунктом `MenuStrip` (как в legacy: `Файл → Изменить пароль`), меню «Вид → Тема» оставить без изменений вторым пунктом.
- В «Файл» добавить один пункт **«Изменить пароль…»** (многоточие, т.к. открывается диалог). Пункт доступен всегда для любого пользователя независимо от ролей.
- Не добавлять «Выход» и другие пункты в рамках этой задачи — иначе расширяется scope и ломаются ожидания тестов.
- Иконку в главном меню не добавлять: текущие пункты главного меню (`Вид → Тема`) без иконок; иконка `HbIcons.PasswordReset` при необходимости может использоваться в контекстном меню позже.

### 2. Диалог `ChangePasswordDialog`

Новый файл `src/HB.Client.Tree/ChangePasswordDialog.cs`:

- `Form`: заголовок «Изменить пароль», `FormBorderStyle.FixedDialog`, `StartPosition.CenterParent`, `MaximizeBox = false`, `MinimizeBox = false`, `ShowInTaskbar = false`.
- Поля (все `TextBox` с `UseSystemPasswordChar = true` и осмысленными `AccessibleName` для тестов/доступности):
  - «Текущий пароль»;
  - «Новый пароль»;
  - «Подтверждение нового пароля».
- Кнопки «ОК» (`AcceptButton`) и «Отмена» (`CancelButton`, `DialogResult = DialogResult.Cancel`).
- Размер формы (`ClientSize`) вычисляется по фактическим границам контролов, без лишнего нижнего отступа (правило из `client.tree-dialog-bottom-padding`).
- Публичные свойства `CurrentPassword` и `NewPassword` (без `Trim()` — пароли не обрезаются).
- Валидация вынесена в статический метод, пригодный для юнит-тестов без показа окна:

  ```csharp
  public static string? Validate(string currentPassword, string newPassword, string confirmPassword)
  ```

  Правила и сообщения:
  - пустой текущий пароль → «Введите текущий пароль.»;
  - пустой новый пароль → «Введите новый пароль.»;
  - `newPassword != confirmPassword` → «Введённые пароли не совпадают.».

- Кнопка «ОК» активна, когда все три поля непустые; по клику вызывается `Validate`. При ошибке показывается `MessageBox` с предупреждением, фокус ставится на проблемное поле, форма не закрывается. При успехе выставляется `DialogResult = DialogResult.OK`.
- Сложность пароля в диалоге не проверяется (единая политика только «непустой» на клиенте и в сервисе); это можно добавить отдельной задачей.
- Стандартная форма WinForms автоматически получает тёмную тему через `Application.SetColorMode` (ADR-0025), ручная раскраска не нужна.

### 3. Application: смена собственного пароля

`IAuthenticationService` (`src/HB.Application/IAuthenticationService.cs`) расширить:

```csharp
Task ChangePasswordAsync(string userName, string currentPassword, string newPassword);
```

`AuthenticationService` (`src/HB.Application/AuthenticationService.cs`) реализует метод:

1. Найти субъект: `await _subjects.FindByNameAsync(userName)`.
2. Если субъект не найден, это не пользователь (`Type != SubjectType.User`) или `PasswordHash` пуст — бросить `HbException("Неверный текущий пароль.")` (не раскрываем существование учётной записи).
3. Проверить текущий пароль: `_hasher.Verify(currentPassword, subject.PasswordHash)`. При несовпадении — `HbException("Неверный текущий пароль.")`.
4. Если `string.IsNullOrEmpty(newPassword)` — `HbException("Новый пароль не может быть пустым.")`.
5. `await _subjects.UpdatePasswordAsync(subject.Id, _hasher.Hash(newPassword))`.

Особенности:

- Используются существующие PBKDF2-хешер и один SQL `UPDATE` в системной БД; новые репозиторные методы, схема и регистрации DI не требуются.
- Метод не помечается ролевыми атрибутами: право на смену подтверждается знанием текущего пароля. В `inproc` root-сервис доступен клиенту через `GetSystemService`, но без текущего пароля сменить пароль нельзя.
- Пароль не тримится; пустой текущий пароль естественно не пройдёт `Verify`.
- Проверка нового пароля на совпадение со старым и минимальную длину не выполняется — поведение совместимо с legacy и текущим `CreateUserAsync`.

### 4. HTTP-адаптер и remote-клиент

`src/HB.Server/Requests.cs` — новый DTO:

```csharp
public sealed class ChangePasswordRequest
{
    public string CurrentPassword { get; set; } = string.Empty;
    public string NewPassword { get; set; } = string.Empty;
}
```

`src/HB.Server/Program.cs` — новый эндпоинт рядом с `/api/auth/login`:

```csharp
app.MapPost("/api/auth/change-password", async (IHbSessionFactory factory, HttpContext ctx, ChangePasswordRequest request) =>
{
    var identity = ReadIdentity(ctx);
    try
    {
        var auth = (IAuthenticationService)factory.GetSystemService(typeof(IAuthenticationService));
        await auth.ChangePasswordAsync(identity.User, request.CurrentPassword, request.NewPassword);
        return Results.Ok();
    }
    catch (HbException ex)
    {
        return Results.BadRequest(new { error = ex.Message });
    }
}).RequireAuthorization();
```

- Имя пользователя берётся **только из JWT** (`ReadIdentity(ctx).User`), в теле запроса нет `userId`/`userName` — сменить чужой пароль по HTTP невозможно.
- Без токена/с просроченным токеном — `401` от `RequireAuthorization`; неверный текущий пароль или пустой новый — `400` с `{ error }`; успех — `200`.
- Эндпоинт не требует роли `root`.

`src/HB.Infrastructure.Remote/HbRemoteSessionFactory.cs`:

- запоминать имя вошедшего пользователя (`_userName`) в `Login(userName, password)` (и при ленивом `Login` из `Open`);
- в `GetSystemService` добавить ветку:

  ```csharp
  if (serviceType == typeof(IAuthenticationService))
  {
      if (_token is null) throw new InvalidOperationException("Not logged in.");
      return new RemoteAuthenticationService(_http, _token, _userName!);
  }
  ```

Новый `src/HB.Infrastructure.Remote/RemoteAuthenticationService.cs` реализует `IAuthenticationService`:

- `ChangePasswordAsync(userName, currentPassword, newPassword)`:
  - если `userName` не совпадает с именем вошедшего пользователя (case-insensitive) — `HbException("Можно изменить пароль только текущего пользователя.")`; это не даёт, например, root-клиенту по ошибке сменить пароль другому пользователю через свой токен;
  - `POST /api/auth/change-password` с `Bearer`-токеном и телом `{ currentPassword, newPassword }`;
  - при неуспешном статусе разобрать тело `{ error }` и бросить `HbException` с этим сообщением (fallback — «Не удалось изменить пароль.»), чтобы пользователь видел «Неверный текущий пароль.» вместо общего `HttpRequestException`;
  - при успехе — завершить без результата.
- `AuthenticateAsync`/`ResolveAsync` — `NotSupportedException`: в HTTP-режиме вход выполняется через `IHbSessionFactory.Login`, а не через этот адаптер.

Важно: после смены пароля выданный JWT остаётся валидным до истечения срока (механизма отзыва нет); текущая HTTP-сессия продолжает работать, а следующий вход потребует новый пароль.

### 5. Клиент: меню, обработчик и обновление контекста

`src/HB.Client.Tree/ComponentModel/TreeContracts.cs`:

- сделать `_password` изменяемым;
- добавить `public void UpdatePassword(string newPassword)` (или `ChangePassword`) — обновляет `_password`;
- закэшированные сессии в `TablespaceSessionRegistry` не сбрасываются: уже открытые сессии остаются рабочими, а новые табличные пространства будут открываться с новым паролем.

`src/HB.Client.Tree/TreeMainForm.cs`:

- создать `fileMenu = new ToolStripMenuItem("Файл")` и `changePasswordItem = new ToolStripMenuItem("Изменить пароль…")`;
- `fileMenu.DropDownItems.Add(changePasswordItem)`;
- порядок в `MenuStrip`: `_menu.Items.Add(fileMenu); _menu.Items.Add(viewMenu);`;
- обработчик `changePasswordItem.Click`:
  1. `using var dialog = new ChangePasswordDialog(); if (dialog.ShowDialog(this) != DialogResult.OK) return;`
  2. получить `IAuthenticationService` через `_context.Factory.GetSystemService(typeof(IAuthenticationService))` (в `inproc` это `AuthenticationService`, в HTTP — `RemoteAuthenticationService`);
  3. вызвать `ChangePasswordAsync(_context.UserName, dialog.CurrentPassword, dialog.NewPassword).GetAwaiter().GetResult()`;
  4. при успехе — `_context.UpdatePassword(dialog.NewPassword)` и `MessageBox.Show(this, "Пароль изменён.", "Изменить пароль", MessageBoxButtons.OK, MessageBoxIcon.Information)`;
  5. при `HbException` — `MessageBox` с текстом ошибки (Warning/Error), при прочих исключениях — `MessageBox` с сообщением об ошибке; приложение не падает (глобальный обработчик остаётся страховкой).

`src/HB.Client.Tree/Program.cs` и `RunSelftest` — см. раздел 6.

### 6. `--selftest`

В `Program.RunSelftest` добавить проверку `CheckChangePassword`:

1. Создать временного пользователя `chpwd_selftest_<guid8>` с паролем `old-pass` через `IHbAdminService.CreateUserAsync`.
2. Получить сервис смены пароля:
   - `inproc`: `context.Factory.GetSystemService(typeof(IAuthenticationService))` — root-сервис может сменить пароль временному пользователю, зная его текущий пароль;
   - `http`: использовать отдельную `HbRemoteSessionFactory(serverUrl)`, войти в неё как временный пользователь (передать `serverUrl` в `RunSelftest`), затем получить `IAuthenticationService` — HTTP-эндпоинт меняет пароль владельца токена.
3. Вызвать `ChangePasswordAsync(tempName, "old-pass", "new-pass")`.
4. Проверить через отдельные фабрики/вызовы (не ломая токен основной сессии в HTTP-режиме):
   - вход с `old-pass` завершается `HbException`;
   - вход с `new-pass` успешен;
   - попытка смены с неверным текущим паролем бросает `HbException`, после чего вход с `new-pass` по-прежнему успешен.
5. В `finally` удалить временного пользователя через `IHbAdminService.RemoveSubjectAsync`.
6. Напечатать `SELFTEST change password: OK`; при нарушении — исключение и ненулевой код выхода.

Запускать только на изолированной паре LocalDB с явными `--system-db`/`--tenant-db`/`--data-dir` (как и остальные проверки).

## Пошаговый план реализации

### Этап 1. Application

1. Добавить `ChangePasswordAsync` в `IAuthenticationService`.
2. Реализовать его в `AuthenticationService` с проверкой текущего пароля и обновлением PBKDF2-хеша.

### Этап 2. HTTP + Remote

1. Добавить `ChangePasswordRequest` в `HB.Server/Requests.cs`.
2. Добавить `POST /api/auth/change-password` в `HB.Server/Program.cs` (имя — из JWT, `RequireAuthorization`, `HbException` → 400).
3. В `HbRemoteSessionFactory` запоминать `_userName` и возвращать `RemoteAuthenticationService` для `typeof(IAuthenticationService)`.
4. Создать `RemoteAuthenticationService` с проверкой совпадения имени, разбором `{ error }` и `NotSupportedException` для остальных методов.

### Этап 3. Клиент дерева

1. Создать `ChangePasswordDialog.cs` с полями, кнопками и статической `Validate`.
2. В `HbTreeContext` сделать пароль изменяемым и добавить `UpdatePassword`.
3. В `TreeMainForm` добавить меню «Файл → Изменить пароль…» и обработчик с вызовом сервиса, обновлением контекста и обработкой ошибок.

### Этап 4. Тесты и selftest

1. `HB.Bootstrap.Tests`: интеграционные тесты смены пароля на временном пользователе.
2. `HB.Server.Tests`: HTTP-тесты (401 без токена, смена своего пароля, ошибка текущего пароля, защита от смены чужого пароля через remote-имя).
3. `HB.Client.Tree.Tests`: актуализировать `ThemeSmokeTests` (новый порядок меню, форма в тёмной теме), добавить тесты валидации диалога и `HbTreeContext.UpdatePassword`.
4. `Program.cs`: `CheckChangePassword` и строка `SELFTEST change password: OK`.

### Этап 5. Документация

1. Добавить ADR `docs/adr/0033-change-own-password.md`: пункт меню, семантика проверки текущего пароля, HTTP-эндпоинт с идентификацией по JWT, поведение активных сессий/JWT.
2. Обновить `docs/PROJECT-OVERVIEW.md` (главное меню `HB.Client.Tree`, состав `IAuthenticationService`, список HTTP-эндпоинтов).
3. После реализации зафиксировать durable-факт в Relate (`ProjectMemory`).

## Тестирование и проверка

### Интеграционные тесты `HB.Bootstrap.Tests` (LocalDB)

Создавать временного пользователя, не менять пароль общего `admin` (в тестовой БД он используется другими тестами):

1. **`Authentication_ChangePassword_ChangesHashAndLogin`**:
   - `admin.CreateUserAsync(name, "old-pass")`;
   - `auth.ChangePasswordAsync(name, "old-pass", "new-pass")`;
   - `factory.Login(name, "old-pass")` → `HbException`;
   - `factory.Login(name, "new-pass")` → успех;
   - в `finally` — `admin.RemoveSubjectAsync(user.Id)`.
2. **`Authentication_ChangePassword_WrongCurrentPassword_Throws`**:
   - вызов с неверным текущим паролем → `HbException`; вход с исходным паролем по-прежнему успешен.
3. **`Authentication_ChangePassword_ValidatesInput`**:
   - пустой новый пароль → `HbException`;
   - несуществующий пользователь и имя группы → `HbException`.

### HTTP-тесты `HB.Server.Tests`

1. **`Auth_ChangePassword_OverHttp`**:
   - через `HbRemoteSessionFactory` войти временным пользователем со старым паролем;
   - получить `IAuthenticationService` через `GetSystemService` и сменить пароль;
   - отдельными фабриками проверить: старый пароль не пускает, новый пускает;
   - проверить, что неверный текущий пароль даёт `HbException` с сообщением сервера (разбор `{ error }`), и пароль не изменился.
2. **`Auth_ChangePassword_RequiresAuthentication`**:
   - `POST /api/auth/change-password` без `Authorization` → `401 Unauthorized`.
3. **`RemoteAuthentication_RejectsOtherUserName`**:
   - `adminFactory` (токен `admin`) вызывает `IAuthenticationService.ChangePasswordAsync(имя_временного_пользователя, ...)` → `HbException`, пароль `admin` и временного пользователя не изменён.
4. В `finally` — удалить временного пользователя через root-`IHbAdminService`.

### Тесты `HB.Client.Tree.Tests` (без БД)

- Обновить `ThemeSmokeTests.TreeMainForm_SwitchesThemeAndPersistsSetting`:
  - `menu.Items[0]` — «Файл» с пунктом «Изменить пароль…»;
  - `menu.Items[1]` — «Вид → Тема»; остальные проверки переключения темы без изменений.
- `Forms_CreateInDarkTheme`: добавить `ChangePasswordDialog` в список создаваемых форм и проверить тёмный фон.
- Новый `ChangePasswordDialogTests`:
  - `Validate` возвращает ошибки для пустого текущего/нового пароля и несовпадения подтверждения;
  - `Validate` возвращает `null` для корректных значений;
  - диалог создаётся, поля замаскированы, кнопки настроены.
- Тест `HbTreeContext.UpdatePassword_NewSessionsUseNewPassword`:
  - fake-фабрика записывает пароль, переданный в `Open`;
  - после `context.UpdatePassword("new")` вызов `GetSession("other")` открывает сессию с `"new"`, а ранее закэшированная сессия не переоткрывается.

### Проверка вручную

- запуск `HB.Client.Tree` на изолированной паре LocalDB;
- «Файл → Изменить пароль…» → неверный текущий пароль → сообщение об ошибке, пароль не изменён;
- несовпадение нового пароля и подтверждения → предупреждение, форма не закрывается;
- успешная смена → сообщение «Пароль изменён»;
- выход и повторный вход: старый пароль не принимается, новый принимается;
- проверить, что после смены пароля можно открыть ранее не открывавшееся табличное пространство (контекст обновлён);
- повторить в режиме `--transport http` (с запущенным `HB.Server`);
- проверить отображение диалога в светлой и тёмной темах.

### Команды проверки

```powershell
dotnet build HB.Migration.sln
dotnet test HB.Migration.sln
dotnet run --project src/HB.Client.Tree -- --selftest --system-db <новое_имя> --tenant-db <новое_имя> --data-dir <свежий_каталог> --tablespace <новое_имя>
```

Учесть известные ограничения: тесты требуют запущенный `MSSQLLocalDB`, не запускать параллельно; `--selftest`/`--demo` пересоздают таблицы в указанных БД, поэтому только изолированные имена.

## Риски и краевые случаи

- **Активные сессии и JWT**: смена пароля не отзывает уже открытые сессии `inproc` и выданные JWT; другие клиенты продолжат работать до перезахода. Это осознанно вне scope; при необходимости отзыв токенов — отдельная задача (нужен список версий/токенов или короткий TTL).
- **Устаревший пароль в контексте**: `HbTreeContext.UpdatePassword` закрывает сценарий смены пароля из этого же окна. Если пароль сменили из другого клиента, текущий контекст хранит старый пароль, и открытие нового ТП потребует перезахода — ограничение существующей модели кэша сессий.
- **Политика паролей**: проверяется только непустота; сложность, длина и запрет совпадения со старым не вводятся, чтобы не менять существующие сценарии создания пользователей. При необходимости — отдельный ADR/задача.
- **Безопасность транспорта**: в HTTP-режиме текущий и новый пароль передаются в теле запроса; для продакшена требуется HTTPS (текущий dev-сервер работает по HTTP). В `inproc` пароли не покидают процесс.
- **Ошибки remote-клиента**: существующие remote-сервисы при ошибках бросают общий `HttpRequestException`; новый `RemoteAuthenticationService` разбирает `{ error }`, чтобы пользователь видел причину. Это локальное улучшение, остальные сервисы не меняются.
- **Совместимость меню/тестов**: добавление меню «Файл» сдвигает индексы `MenuStrip`; нужно обновить `ThemeSmokeTests`, чтобы не сломать проверку темы.
- **Тестовые данные**: нельзя менять пароль `admin` в общих тестовых/рабочих БД; все проверки — на временных пользователях с очисткой в `finally`.
- **Legacy**: старый MD5-механизм и legacy-клиент не затрагиваются; новый пароль сохраняется только в PBKDF2-формате нового ядра.

## Критерии готовности

- В главном окне `HB.Client.Tree` есть меню «Файл → Изменить пароль…», доступное любому вошедшему пользователю.
- Пункт открывает диалог «Изменить пароль» с полями «Текущий пароль», «Новый пароль», «Подтверждение нового пароля»; пустые значения и несовпадение подтверждения отклоняются с понятным сообщением.
- При верном текущем пароле новый PBKDF2-хеш сохраняется; старый пароль перестаёт работать, новый работает; при неверном текущем пароле пароль не меняется.
- После успешной смены `HbTreeContext` обновляет пароль для новых сессий; показывается сообщение «Пароль изменён».
- Работает в `inproc` и через HTTP: `POST /api/auth/change-password` с `RequireAuthorization`, именем из JWT и `400 { error }` для ошибок; `RemoteAuthenticationService` подключён в `HbRemoteSessionFactory`.
- Сборка `HB.Migration.sln` без ошибок/предупреждений; тесты зелёные; `--selftest` выводит `SELFTEST change password: OK`; ручная проверка на изолированной паре LocalDB пройдена.
- Документация (`ADR-0033`, `PROJECT-OVERVIEW`) актуализирована.
