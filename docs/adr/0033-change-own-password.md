# ADR-0033: Смена собственного пароля пользователем

- Статус: принято
- Дата: 2026-12-22
- Дополняет: ADR-0004, ADR-0025

## Контекст

В legacy-клиенте `HB.Client` был пункт «Файл → Изменить пароль» (`ChangePassw`), позволявший вошедшему пользователю сменить собственный пароль после проверки текущего. В новом дереве-клиенте `HB.Client.Tree` главное меню содержало только «Вид → Тема», `IAuthenticationService` умел только проверять пароль при входе, а `IHbAdminService.ResetPasswordAsync` был доступен только роли `root` (класс помечен `[HbRequiresRole("root")]`) и предназначен для административного сброса.

## Решения

### 1. Application

- В `IAuthenticationService` добавлен метод:

  ```csharp
  Task ChangePasswordAsync(string userName, string currentPassword, string newPassword);
  ```

- `AuthenticationService` находит субъекта по имени и проверяет, что это пользователь с непустым `PasswordHash`. Если субъект не найден, является группой или текущий пароль не проходит `IPasswordHasher.Verify`, бросается `HbException("Неверный текущий пароль.")` (существование учётной записи не раскрывается).
- Пустой новый пароль отклоняется `HbException("Новый пароль не может быть пустым.")`.
- Новый пароль хешируется PBKDF2 (тот же `Pbkdf2PasswordHasher`) и сохраняется через существующий `ISubjectRepository.UpdatePasswordAsync(subject.Id, hash)`.
- Метод не имеет ролевых атрибутов: право на смену подтверждается знанием текущего пароля. Схема системной БД и регистрации DI не меняются.

### 2. HTTP и remote

- Новый эндпоинт `POST /api/auth/change-password` с `RequireAuthorization()`:
  - тело запроса — `ChangePasswordRequest { CurrentPassword, NewPassword }`;
  - имя пользователя берётся только из JWT (`ReadIdentity(ctx).User`), поэтому сменить чужой пароль по HTTP невозможно;
  - без/с недействительным токеном — `401`; `HbException` (неверный текущий пароль, пустой новый) — `400 { error }`; успех — `200`;
  - роль `root` не требуется.
- `HbRemoteSessionFactory` запоминает имя вошедшего пользователя (`_userName`) в `Login` и возвращает `RemoteAuthenticationService` для `IAuthenticationService` через `GetSystemService(typeof(IAuthenticationService))`.
- `RemoteAuthenticationService`:
  - проверяет, что переданное имя совпадает с именем владельца токена (case-insensitive), иначе `HbException("Можно изменить пароль только текущего пользователя.")`;
  - отправляет `POST /api/auth/change-password` с `Bearer`-токеном; при ошибке разбирает `{ error }` и бросает `HbException` с сообщением сервера;
  - `AuthenticateAsync`/`ResolveAsync` не поддерживаются — вход в HTTP-режиме выполняет `IHbSessionFactory.Login`.
- Смена пароля не отзывает уже выданные JWT и открытые `inproc`-сессии: текущая сессия продолжает работать, следующий вход требует новый пароль.

### 3. Клиент дерева

- В `TreeMainForm` добавлено верхнеуровневое меню «Файл» первым пунктом `MenuStrip` с пунктом «Изменить пароль…»; меню «Вид → Тема» остаётся вторым. Пункт доступен любому вошедшему пользователю.
- Новый `ChangePasswordDialog`:
  - поля «Текущий пароль», «Новый пароль», «Подтверждение нового пароля» (все с `UseSystemPasswordChar = true` и `AccessibleName`);
  - кнопки «ОК»/«Отмена», `ClientSize` по фактическим границам контролов;
  - статический `Validate(current, new, confirm)` проверяет непустые значения и совпадение нового пароля с подтверждением; при ошибке показывается предупреждение и форма не закрывается;
  - кнопка «ОК» активна только когда все три поля непустые.
  - Стандартная форма WinForms получает тёмную тему через `Application.SetColorMode` (ADR-0025).
- Обработчик пункта меню открывает диалог, получает `IAuthenticationService` через `Factory.GetSystemService`, вызывает `ChangePasswordAsync(_context.UserName, current, new)`, при успехе вызывает `HbTreeContext.UpdatePassword(newPassword)` и показывает «Пароль изменён.». Ошибки `HbException` и прочие исключения показываются через `MessageBox` без падения приложения.
- `HbTreeContext.UpdatePassword` обновляет пароль, используемый `TablespaceSessionRegistry` при ленивом `factory.Open(...)` для ещё не открытых табличных пространств; уже открытые сессии остаются рабочими.

### 4. Проверка

- `HB.Bootstrap.Tests`: `Authentication_ChangePassword_ChangesHashAndLogin`, `Authentication_ChangePassword_WrongCurrentPassword_Throws`, `Authentication_ChangePassword_ValidatesInput` (все на временных пользователях).
- `HB.Server.Tests`: `Auth_ChangePassword_OverHttp`, `Auth_ChangePassword_RequiresAuthentication`, `RemoteAuthentication_RejectsOtherUserName`.
- `HB.Client.Tree.Tests`: `ChangePasswordTests` (валидация диалога, поля/кнопки, `HbTreeContext.UpdatePassword`), обновлённые `ThemeSmokeTests` (состав меню и форма в тёмной теме).
- `--selftest`: `SELFTEST change password: OK` (временный пользователь; в HTTP-режиме — отдельная `HbRemoteSessionFactory` под временным пользователем, чтобы не подменять токен основной сессии).

## Ограничения

- Политика паролей ограничена проверкой непустоты; сложность, длина, история и запрет совпадения со старым паролем не вводятся.
- Нет отзыва активных сессий и JWT после смены пароля.
- В HTTP-режиме пароль передаётся в теле запроса; для продакшена требуется HTTPS.
- Если пароль изменён из другого клиента, текущий `HbTreeContext` хранит старый пароль, и открытие нового табличного пространства потребует повторного входа.
- Legacy-клиент и его MD5-механизм не изменяются.
