# План: исправление установки, обновления и удаления HomeBuh 3.0

> Статус на 2026-12-24: реализовано (см. раздел 6). Автоматические проверки и сборка MSI пройдены; полный ручной smoke с реальной установкой/удалением под UAC требует прав администратора и отдельного прогона на чистом профиле/VM.

- Дата: 2026-12-24
- Связано: ADR-0037 (`docs/adr/0037-installer.md`), `docs/plans/installer-plan.md`, проверка установки от 24.12.2026
- Область: `installer/HomeBuh.Setup/Product.wxs`, `build/installer.ps1`, `src/HB.Setup`, тесты `HB.Setup.Tests`

## 1. Подтверждённые дефекты (что устраняем)

1. **UI-установка не выполняет post-install действия.** Кнопка «Установить» в `OptionsDlg` публикует `Remove` для невыбранных фич (`Product.wxs:217,219,221`), из-за чего `REMOVE` становится непустым (`Server,WebUI`), а все CA с условием `NOT REMOVE` (`Product.wxs:168-175`) пропускаются. Подтверждено состоянием машины: файлы и ярлык установлены, `C:\ProgramData\SARAFF\HB 3.0` не создавался.
2. **Машино-зависимые CA выполняются немедленно с урезанным токеном UAC.** Все CA объявлены `Execute="immediate"`; для immediate CA атрибут `Impersonate="no"` игнорируется (ICE68), а под UAC immediate CA работают от имени запустившего пользователя с filtered token. Запись в `Program Files`, создание временной службы `HomeBuhInit`, правило брандмауэра и очистка службы требуют прав администратора/SYSTEM. Нужно перевести их на `Execute="deferred" Impersonate="no"`.
3. **Очистка при удалении не срабатывает.** `CleanupData` (seq 6598) и `RemoveFirewallRule` (seq 6599) стоят после `RemoveFiles` (seq 3500) и используют `FileRef="SetupExe"`: к моменту запуска `HB.Setup.exe` уже удалён. `REMOVE_DATA=1` не удаляет службу/БД, правило брандмауэра остаётся.
4. **Пересобранный MSI 3.0.0 не обновляет установленный 3.0.0.** `ProductCode` генерируется заново, а `MajorUpgrade` по умолчанию исключает равную версию (`Upgrade` table: `VersionMax=3.0.0`, attributes=1). Итог — side-by-side установка и старые файлы (равная версия файлов не перезаписывается).
5. **Обновление/ремонт ломают выбор компонентов и конфигурацию.** `OptionsDlg` показывается и при `Installed`, значения `INSTALL_*` не инициализируются из фич; `MigrateFeatures` не включён. `configure` при обновлении перезаписывает `installation.json` дефолтными `inproc/localhost/5000`. `run-service-init`/`init` требуют пароль даже если БД уже инициализирована, а при upgrade пароль не передаётся.
6. **Нарушение правил MSI для ярлыка.** `ClientShortcutComponent` в per-machine пакете имеет keypath `HKCU` (`Product.wxs:81-90`) — ICE38/ICE43/ICE57, проблемы repair для других пользователей.
7. **Неполная валидация UI и предпосылок.** Нет проверки `TRANSPORT`, непустых/корректных host/port/web-port, занятости порта, LocalDB и Docker; текст `ValidationError` обещает проверки, которых нет.
8. **Сгенерированные файлы не удаляются при полном удалении:** `Server\appsettings.Production.json`, `Web\docker-compose.yml`, `start-web.cmd`, `stop-web.cmd` (не входят в File table MSI).

## 2. Этапы работ

### Этап 1. Conditions и планирование CA (критично)

Файл: `installer/HomeBuh.Setup/Product.wxs`

- Заменить все установочные условия `NOT REMOVE` на `NOT (REMOVE = "ALL")` (кавычки обязательны, `REMOVE` — свойство MSI). Затрагивает:
  - `PrepareDirs`, `ConfigureBase`, `ConfigureServer`, `ConfigureWeb`, `InitServiceDb`, `AddFirewallRule`, `InitUserDb`, `DeployWeb`.
- Для feature-зависимых CA сохранить `&Server = 3` / `&WebUI = 3` / `&Client = 3`.
- Проверить, что после клика «Установить» в UI `REMOVE` не мешает установке выбранных фич; при желании убрать публикацию `Remove` для фич, которых нет, но условие `NOT (REMOVE = "ALL")` обязательно в любом случае.
- Пересмотреть `InstallUISequence`/`InstallExecuteSequence` после изменения типов CA (см. этап 2).

**Приёмка:** в собранном MSI все install-CA имеют условие с `REMOVE = "ALL"` (или эквивалент), нет `NOT REMOVE`; интерактивная установка Client inproc создаёт `ProgramData\SARAFF\HB 3.0`.

### Этап 2. Разделение привилегированных и пользовательских CA

Файл: `installer/HomeBuh.Setup/Product.wxs`, при необходимости `src/HB.Setup`

Целевая модель:

| CA | Execute / Impersonate | Примечание |
|---|---|---|
| `PrepareDirs` | deferred / no (SYSTEM) | передать `--user-sid "[UserSID]"`, чтобы создалась папка реального пользователя, а не `S-1-5-18` |
| `ConfigureBase` | deferred / no | передать `--user-sid "[UserSID]"` и `--preserve-existing` (этап 3) |
| `ConfigureServer` | deferred / no | пишет в `Program Files`, нужен SYSTEM |
| `ConfigureWeb` | deferred / no | пишет в `Program Files\Web` и правит серверный конфиг |
| `InitServiceDb` | deferred / no | создаёт временную службу/экземпляр LocalDB под `NETWORK SERVICE` |
| `AddFirewallRule` | deferred / no | правило брандмауэра |
| `InitUserDb` | immediate (пользователь) или deferred / yes | должно идти от имени установившего пользователя; пользовательская БД `MSSQLLocalDB` в его профиле |
| `DeployWeb` | immediate (пользователь), Return=ignore | `docker load/compose` в контексте пользователя |
| `CleanupData` | deferred / no | на удалении, до `RemoveFiles` |
| `RemoveFirewallRule` | deferred / no | на удалении, до `RemoveFiles` |

- Сохранить `Return="check"` для установочных CA, `Return="ignore"` для `DeployWeb`/удаления по текущему замыслу.
- Оставить `HideTarget="yes"` у CA с `ADMIN_PASSWORD`; проверить, что пароль не попадает в `msiexec /l*v`.
- Проверить, что свойства в `ExeCommand` deferred-CA корректно подставляются на этапе планирования скрипта (при необходимости — стандартная пара immediate set-property → deferred CA с `CustomActionData`).
- Убедиться, что `PrepareDirs` (deferred SYSTEM) не пытается определить SID сам; SID передаётся из MSI (`[UserSID]`), а `configure`/`configure-server`/`configure-web` не создают лишнюю папку `S-1-5-18`.

**Приёмка:** `wix build` без ICE68/предупреждений о NoImpersonate на immediate CA; установка из-под обычного пользователя с UAC (over-the-shoulder) и из elevated PowerShell выполняет все CA; нет файлов/папок от `S-1-5-18` в `Data\Users`.

### Этап 3. Major upgrade, same-version и сохранение конфигурации

Файлы: `installer/HomeBuh.Setup/Product.wxs`, `src/HB.Setup/SetupOperations.cs`, `src/HB.Setup/Program.cs`, тесты `HB.Setup.Tests`

- В `Product.wxs`: `<MajorUpgrade AllowSameVersionUpgrades="yes" MigrateFeatures="yes" ... />`; проверить таблицу `Upgrade` (одинаковая версия детектируется, атрибут `MigrateFeatures` установлен).
- Зафиксировать политику версий: релизы получают новую `ProductVersion`; локальные пересборки одной версии допустимы благодаря `AllowSameVersionUpgrades`.
- `HB.Setup configure`: добавить `--preserve-existing` (или аналогичный флаг); при существующем валидном `installation.json` сохранять `transport/server/database/web` (обновлять только отсутствующие/явно переданные поля). `ConfigureBase` в MSI передаёт этот флаг.
- Убедиться, что `Jwt:Key`, `Cors:AllowedOrigins`, `Server:ListenUrls` не теряются при upgrade (ConfigureServer читает существующий конфиг и сохраняет ключ).
- `OptionsDlg`: показывать только для первичной установки: `NOT Installed AND NOT WIX_UPGRADE_DETECTED`; на upgrade/repair не перезаписывать выбор фич и `REMOVE` значениями по умолчанию.
- `HB.Setup init` / `run-service-init`: если системная/рабочая БД уже существуют и инициализированы, завершаться успешно без пароля; пароль требовать только при первой инициализации. Тесты на идемпотентность и на upgrade без повторной инициализации/потери данных.
- Проверить, что при upgrade старого Server-продукта `ServiceControl Stop="both"` останавливает `HomeBuhServer` до замены файлов, а новый сервис запускается после миграции.

**Приёмка:** установка 3.0.0 (Server+Client) → пересобранный 3.0.0 и → 3.0.1: в ARP одна запись, состав компонентов сохранён, `installation.json`/JWT/CORS/БД сохранены, `HB.Setup init` не пересоздаёт таблицы, служба работает.

### Этап 4. Удаление и очистка

Файл: `installer/HomeBuh.Setup/Product.wxs` (+ `src/HB.Setup` при необходимости)

- `CleanupData`: `Before="RemoveFiles"` (например, seq < 3500), условие `REMOVE = "ALL" AND REMOVE_DATA = "1" AND NOT UPGRADINGPRODUCTCODE`; deferred / no.
- `RemoveFirewallRule`: `Before="RemoveFiles"`, после `CleanupData`, условие `REMOVE = "ALL" AND NOT UPGRADINGPRODUCTCODE`; deferred / no.
- Убедиться, что `HB.Setup.exe` ещё существует при выполнении обоих CA (или запускать из Binary, если решено отказаться от FileRef).
- Добавить удаление сгенерированных файлов при полном удалении (`Server\appsettings.Production.json`, `Web\docker-compose.yml`, `start-web.cmd`, `stop-web.cmd`) через `RemoveFile`/CA только при `REMOVE = "ALL" AND NOT UPGRADINGPRODUCTCODE`; данные в `ProgramData` по умолчанию сохранять.
- Проверить, что `REMOVE_DATA=1` удаляет экземпляр `HomeBuhServer`, файлы `Data\Service`, `.mdf/.ldf` в `Data\Users`, но не трогает общий `MSSQLLocalDB`.

**Приёмка:** удаление без `REMOVE_DATA` сохраняет `installation.json`/данные и снимает службу/правило; удаление с `REMOVE_DATA=1` очищает перечисленное; повторная установка после удаления проходит с нуля.

### Этап 5. Ярлык, UI-валидация и предпосылки

Файлы: `installer/HomeBuh.Setup/Product.wxs`, при необходимости `src/HB.Setup`

- `ClientShortcutComponent`: заменить keypath `HKCU` на `HKLM` (например, `Software\SARAFF\HomeBuh\3.0`, значение `ClientShortcut=1`) или файловый keypath; убрать запись в `HKCU`; сохранить `RemoveFolder On="uninstall"`. Проверить отсутствие ICE-предупреждений.
- В `OptionsDlg` добавить условия валидации перед `EndDialog`:
  - выбран хотя бы один компонент;
  - `TRANSPORT` — `inproc`/`http`;
  - для HTTP и/или Server: непустой `SERVER_HOST`, `SERVER_PORT` — целое 1..65535, `WEB_PORT` — целое 1..65535;
  - пароль обязателен, когда нужна инициализация БД (Server или Client+inproc).
- Расширить `ValidationError` конкретными сообщениями (или сделать отдельные диалоги).
- Опционально (по матрице из `installer-plan.md`): проверка доступности LocalDB для Client inproc/Server, `docker version`/`docker compose version` для WebUI, занятости порта для локального Server; при отсутствии предпосылки блокировать «Установить» с понятным текстом. Проверки выполнять в UI/immediate CA только на чтение, без изменений системы.
- В `OptionsDlg` инициализировать `INSTALL_*` значениями по умолчанию явно, чтобы чекбоксы и `AddLocal/Remove` не расходились.

**Приёмка:** пустой пароль/неверный порт/недоступный Docker дают понятное сообщение, установка не стартует; диалог не появляется при repair/upgrade; второй пользователь не ломает repair ярлыка.

## 3. Проверки и тесты

### Автоматические/табличные
- `dotnet build HB.Migration.sln`, `dotnet test HB.Migration.sln` (включая новые тесты `HB.Setup.Tests`: preserve-existing, init без пароля при существующей БД, SID/файлы).
- Статическая проверка собранного MSI (PowerShell + `WindowsInstaller.Installer`): условия CA, типы CA (deferred/NoImpersonate/in-script), порядок `CleanupData`/`RemoveFirewallRule` относительно `RemoveFiles`, таблица `Upgrade`, отсутствие `HKCU`-keypath.
- Сборка: `build/installer.ps1`; проверить `HomeBuh-3.0.0-x64.msi` и payload.
- `msiexec /l*v` на установке/удалении: нет ошибок CA, нет пароля в логе.

### Ручной/автоматизированный smoke (чистый профиль/VM)
1. Интерактивно: Client inproc + пароль; `/qn ADDLOCAL=Client ADMIN_PASSWORD=...`.
2. Client HTTP localhost + Server.
3. Client HTTP свой хост без Server.
4. Server only.
5. WebUI + Server.
6. Все компоненты.
7. Upgrade: 3.0.0 → пересобранный 3.0.0; 3.0.0 → 3.0.1.
8. Repair после установки.
9. Uninstall с `REMOVE_DATA=0` и `REMOVE_DATA=1`.
10. Установка из UAC over-the-shoulder (обычный пользователь + админ) и из elevated-консоли.

Для каждой конфигурации проверять:
- файлы в `Program Files\SARAFF\HB 3.0`, ярлык и его иконку;
- `C:\ProgramData\SARAFF\HB 3.0\installation.json` (transport/host/port/url/dataDirectory);
- `Data\Users\<SID>\HB_Primary_System.mdf`/`HB_Primary_Work.mdf`, ACL (владелец Full, администраторы/SYSTEM Full, чужой пользователь без доступа), отсутствие `S-1-5-18`;
- `Data\Service`, `appsettings.Production.json` (`Jwt:Key`, `ListenUrls`, `Cors:AllowedOrigins`), ACL `NETWORK SERVICE` Modify;
- служба `HomeBuhServer` от `NT AUTHORITY\NETWORK SERVICE`, автозапуск, `http://<host>:<port>/api/health` → ok, вход администратором;
- Web: `docker-compose.yml`, `start-web.cmd`, `stop-web.cmd`, CORS origin, `/healthz`, вход из браузера;
- отсутствие дублей в «Установка и удаление программ» после upgrade;
- отсутствие секретов в логах установки.

## 4. Документация и память

- Обновить `docs/adr/0037-installer.md`: условия CA `NOT (REMOVE = "ALL")`, deferred/noimpersonate для привилегированных действий, порядок очистки до `RemoveFiles`, `AllowSameVersionUpgrades`/`MigrateFeatures`, сохранение конфигурации, keypath ярлыка, UI-валидация.
- Отметить выполнение в этом плане (чек-лист/даты) и при необходимости обновить `docs/plans/installer-plan.md`.
- После проверки обновить `ProjectMemory` в Relate (заменить запись `installer-verified-failures` на подтверждённые исправленные факты/команды проверки).

## 5. Риски и ограничения

- Deferred CA не читают свойства напрямую: проверить подстановку в `ExeCommand`; при необходимости использовать `CustomActionData` и immediate-сеттеры (пароль — с `HideTarget`).
- `InitUserDb` должен выполняться в контексте пользователя, а не SYSTEM — иначе БД уйдёт в профиль SYSTEM/S-1-5-18.
- `DeployWeb` в elevated-контексте может не видеть Docker Desktop пользователя — оставить в пользовательском контексте и `Return="ignore"`.
- `AllowSameVersionUpgrades="yes"` меняет поведение для одинаковых версий: убедиться, что даунгрейд по-прежнему блокируется (`DowngradeErrorMessage`).
- Тестирование установки требует прав администратора/UAC; на текущей машине уже установлен старый продукт `{EBCA6B82-19DD-4D26-AF93-2D6DC1FB7854}` — перед проверкой сценариев его нужно корректно удалить или тестировать на чистом профиле/VM.

## 6. Статус выполнения (2026-12-24)

Выполнено:
- `Product.wxs`: условия install-CA заменены на `NOT (REMOVE = "ALL")`; привилегированные CA переведены на `deferred` + `Impersonate="no"`, пользовательские `InitUserDb`/`DeployWeb` — на `deferred` + `Impersonate="yes"`; в `prepare`/`configure` передаётся `[UserSID]`; `CleanupData`/`RemoveFirewallRule`/`CleanupFiles` перенесены до `RemoveFiles` (seq 3497–3499); добавлен `cleanup-files`; `MajorUpgrade` получил `AllowSameVersionUpgrades="yes"` и `MigrateFeatures="yes"`; `OptionsDlg` показывается только для первичной установки; добавлена валидация параметров через `PARAMS_OK`; ярлык перенесён в компонент `HB.Client.Tree.exe` (advertised + `DISABLEADVTSHORTCUTS=1`, файловый keypath без HKCU).
- `HB.Setup`: `--preserve-existing` и сохранение `installation.json`/JWT; `configure` валидирует диапазон портов; `init`/`run-service-init` идемпотентны и допускают пустой пароль при уже инициализированной БД; добавлен `cleanup-files`; исправлен `LocalDb.InstanceExists`/`EnsureStarted` (локализованный `sqllocaldb info <name>` возвращает 0 для отсутствующего экземпляра — теперь проверяется список `sqllocaldb info`).
- `build/installer.ps1`: генерация ярлыка и `RemoveFolder` в компоненте клиентского exe; сборка `HomeBuh-3.0.0-x64.msi` прошла (только ожидаемые предупреждения ICE61/ICE90).
- Тесты: `dotnet test tests/HB.Setup.Tests` — 13/13; ручная проверка `init` (без пароля на новой БД — ошибка, с паролем — ok, повторно без пароля — ok, `verify` — ok) на временном экземпляре LocalDB с последующей очисткой.
- Проверено по таблицам MSI: типы CA (`3090`, `3154`, `9234`, `11282`, `1106`), условия, порядок относительно `RemoveFiles`, `Upgrade` (attributes `513`/`2`), отсутствие `HKCU` в `Registry`, порядок `ControlEvent` кнопки «Установить».

Дополнительно по итогам проверки установки 20:24:
- добавлен ярлык на общем рабочем столе (`DesktopFolder`) рядом с ярлыком меню «Пуск» (генерация в `build/installer.ps1`, сборка MSI перевыпущена);
- добавлена UI-проверка: при `TRANSPORT=http` и `SERVER_HOST` = `localhost`/`127.0.0.1` требуется выбранный компонент `Server`, иначе `ValidationError`;
- `OptionsDlg` не показывается при major upgrade (`WIX_UPGRADE_DETECTED`): чтобы добавить `Server`/`WebUI` к уже установленному Client-only продукту, нужен `ADDLOCAL=Client,Server,WebUI` (тихая установка) или удаление и повторная интерактивная установка; `ARPNOMODIFY=1` скрывает «Изменить» в ARP.
- Найдена и исправлена причина «отмеченные Server/WebUI не установились»: в Property table были `INSTALL_SERVER=0` и `INSTALL_WEB=0`; MSI CheckBox считает флажок отмеченным при любом непустом значении свойства, поэтому флажки выглядели отмеченными, но условия `INSTALL_SERVER = 1`/`INSTALL_WEB = 1` были ложными и `Remove` снимал фичи. Значения по умолчанию для Server/WebUI удалены (не отмечены, пока пользователь их не включит); для Client оставлено `INSTALL_CLIENT=1`.

По итогам попытки установки 20:53 (ошибка MSI 1722 в `ConfigureServer`): причина — завершающий `\` в `--install-dir "[INSTALLDIR]"` экранировал закрывающую кавычку в командной строке deferred-CA; `HB.Setup configure-server` получал искажённые аргументы и завершался с ошибкой. Исправлено на `--install-dir "[INSTALLDIR]."`; MSI пересобран, цель `ConfigureServer` проверена по таблице `CustomAction`, локальный вызов `configure-server` с путём `\.` проверен.

По итогам попытки установки 25.12.2026 (ошибка MSI 1722 в `ConfigureBackup`): причина двойная — завершающий `\` в `--backup-dir` экранировал закрывающую кавычку deferred-CA, а при пути без `\` `PrepareBackupDirectoryAcl` под SYSTEM снимал наследование ACL с уже существующего каталога пользователя до выдачи прав, после чего `icacls /grant` получал отказ доступа. Исправлено: в `Product.wxs` передаётся `--backup-dir "[BACKUP_DIR]\."` и `--user-sid "[UserSID]"`; ACL каталогов теперь настраивается в порядке «выдать явные права (владелец/администраторы/SYSTEM/NetworkService) → снять наследование» (общий `ResetDirectoryAcl` с fallback на `takeown`), добавлена нормализация завершающих разделителей и тест `ConfigureBackup_NormalizesTrailingSeparatorDotSegment_AndKeepsOwnerAccess`.

Осталось выполнить вручную (требует UAC/чистого профиля): матрица из раздела 3 (интерактивная и тихая установка Client/Server/WebUI, upgrade 3.0.0→3.0.0 и 3.0.1, repair, uninstall с `REMOVE_DATA=0/1`, UAC over-the-shoulder).
