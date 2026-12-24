# План: тонкий веб-клиент `HB.Web` (React + TypeScript + Vite + Ant Design, отдельный хостинг в Docker, ru/en)

> Статус: реализовано (2026-12-22). Фактические решения, отличия от плана (Vite 7.3.8/Vitest 4.1.12, обход пути с `#` через `scripts/run-vite.mjs`), проверки и ограничения зафиксированы в `docs/adr/0035-web-thin-client.md`.

## Цель

Добавить тонкий веб-клиент к существующему HTTP-адаптеру `HB.Server` без изменения домена и бизнес-логики:

- SPA на **React 19 + TypeScript + Vite**, UI-кит — **Ant Design (`antd` 6)**: это React-аналог NG-ZORRO (та же дизайн-система Ant Design; NG-ZORRO — Angular-only и с React несовместима, выбор подтверждён заказчиком);
- **отдельный хостинг фронтенда**: статика собирается в самостоятельный Docker-образ на nginx и разворачивается отдельно от `HB.Server`; API вызывается по другому origin (CORS на `HB.Server`), адрес API задаётся в рантайме через `HB_API_BASE_URL` (один образ на все окружения);
- в разработке — Vite dev-server (прокси `/api` либо прямой cross-origin через CORS);
- рабочий вход, выбор табличного пространства, смена пароля, темы (светлая/тёмная/системная);
- **мультиязычность (русский и английский)**: выбор языка (System / Русский / English) с сохранением и мгновенным применением в SPA; все строки UI, подписи перечислений, валидация и клиентские ошибки — из ресурсов; `Accept-Language` во всех запросах к `HB.Server`, чтобы серверные ошибки, подписи отчётов и OLAP приходили на выбранном языке (серверный контракт уже реализован: `HB.Localization`, middleware `Accept-Language`, `OlapResultDto.Code`/`/api/olap?code=`); терминология — по глоссарию `docs/plans/localization-plan.md`;
- покрытие ключевых сценариев настольного `HB.Client.Tree`: расходы/доходы, проводки, счета, валюта/остатки, отчеты и OLAP, администрирование (роль `root`);
- минимальные изменения серверной части: CORS-политика с настраиваемыми origin'ами и тесты к ней; `HB.Server` **не** раздаёт статику и не делает SPA-fallback; серверная локализация не переделывается — веб-клиент использует уже существующий контракт.

## Текущее состояние (диагностика)

| Место | Факт |
|---|---|
| `src/HB.Server/Program.cs` | ASP.NET Core Minimal API (`net8.0`), маршруты `/api/*`, JWT Bearer, `X-Hb-Tablespace` с кодами `400`/`403`, ошибки в формате `{ error }`. CORS, статика/`wwwroot`, OpenAPI не подключены. |
| `src/HB.Server/Program.cs:47-52` | Локализация запроса уже реализована (по `docs/plans/localization-plan.md`): middleware до аутентификации читает `Accept-Language`, вызывает `HbLocalization.ResolveTag` (поддержка `ru`/`en`, `q`-веса, default — `ru`) и выставляет только `CultureInfo.CurrentUICulture` на время запроса (`CurrentCulture` не меняется). Ошибки `{ error }`, подписи отчётов и OLAP приходят локализованными. |
| `src/HB.Server/Program.cs:74-138` | `POST /api/auth/login` `{ user, password }` → `{ token, refreshToken, roles, tablespaces }` (имени пользователя в теле нет — оно в claim `sub` access-токена); `POST /api/auth/refresh` `{ refreshToken }` → `{ token, refreshToken }` (без `roles`/`tablespaces`); `POST /api/auth/change-password` возвращает новую пару токенов. |
| `src/HB.Server/JwtTokenService.cs` | Access 15 мин, refresh 7 дней, `sub`/`role`/`stamp`/`token_type`; роли и штамп перепроверяются по БД на каждом запросе (ADR-0034); logout-эндпоинта нет. |
| `src/HB.Server/Program.cs:140-388` | Данные: `GET/POST /api/accounts`, `GET/PUT/DELETE /api/accounts/{id}`, `POST /api/accounts/{id}/merge|move`; `GET/POST /api/transactions`, `PUT/DELETE /api/transactions/{id}`; `GET /api/report?path&start&end`; `GET /api/olap?level&start&end&catalog&name&code`; `GET /api/balances`; `GET /api/base-currency`. Все требуют Bearer и `X-Hb-Tablespace`. |
| `src/HB.Server/Program.cs:466-585` | Администрирование (`/api/admin`, политика `root`): users, groups, memberships, tablespaces, acl, `subjects/{id}` (DELETE), `subjects/{id}/password` (POST). Заголовок `X-Hb-Tablespace` не нужен. |
| `src/HB.Contracts/*`, `src/HB.Domain/*` | DTO отчётов/OLAP/админки: `ReportNodeDto` (`path` opaque, `name`, `sum`, `hasChildren`), `OlapRowDto` (`rowHeaders`, `columnHeaders`, `pageHeaders`, `value`), `OlapResultDto` (`code` — стабильный идентификатор, `dimensionName`/поля — локализованные подписи; `HB.Contracts/Dtos.cs:39-41`), `Admin*Dto`, `CurrencyBalance`. `Account` и `Transaction` берутся из `HB.Domain`. JSON Minimal API — camelCase, перечисления — числа (`AccountKind`: Article=0, Group=1; `AccountDomain`: None=0…Liability=5; `OperationKind`: None=0…Denomination=11; `HbOlapDetailLevel`: Year=1, Quarter=2, Month=3). Конвертеров enum/дат не настроено. |
| `src/HB.Server/Program.cs:323-346,454-466` | OLAP: `/api/olap` принимает `code` (приоритетно, сравнение с `IHbOlapReport.Code`) и `name` (совместимость; принимает и код); `DescribeOlapReport` заполняет `Code`. `ReportNodeDto.Path` — стабильный opaque-ключ, `Name` локализуется провайдером отчёта. |
| `src/HB.Localization/*` | Общий проект локализации (`.resx`, ru — нейтральный, en — саттелит): `HbLanguage { System, Russian, English }`, `HbLocalization` (`Resolve`, `CultureFor`, `Apply`, `TagForCurrent`, `ResolveTag`, `TryParse`), `HbText.Get/Format`, `HbKeys`. Использует `CurrentUICulture`; форматы — по `CurrentCulture` (ОС). |
| `docs/plans/localization-plan.md` | Согласованные решения и **глоссарий ru→en** (обязателен для веб-клиента): язык по умолчанию `System` с откатом на `ru` для прочих культур; бренд в en — `HomeBuh` (ru — «Домашняя бухгалтерия HB»); форматы чисел/дат следуют региональным настройкам ОС/браузера, а не языку UI; данные пользователя и демо-данные не переводятся; названия провайдеров валют переводятся; язык desktop-клиентов применяется после перезапуска. |
| `src/HB.Client.Tree/OlapReportView.cs:10-24` | OLAP-представление — плоская таблица: колонки `RowFields + ColumnFields + PageFields + DataField`, значения берутся из `RowHeaders`/`ColumnHeaders`/`PageHeaders`/`Value`. |
| `src/HB.Client.Tree/AddExpenseForm.cs:49-62,438-468` | Расход: группы `AccountDomain.Expense + Group`, статьи `Expense + Article`, валютные счета `Currency` с `CurrencyCode`; сохранение: дебет — валютный счёт, кредит — статья, `OperationKind=None`, `Quantity=1`; «Ещё» сохраняет и продолжает ввод. Новая статья получает код по `ExpenseAccountCodes.NextArticleCode` (`group.Code + "." + N`). |
| `src/HB.Infrastructure.Remote/HbTokenProvider.cs` | Эталон поведения токенов для клиента: access/refresh в памяти, single-flight refresh под `SemaphoreSlim`, при `401` один повтор запроса. |
| `tests/HB.Server.Tests/HttpAdapterIntegrationTests.cs` | Сервер поднимается через `Program.BuildApp` на эфемерном порту; тестовая LocalDB `HB_System_Http`/`HB_Tenant_Http`, `admin/admin123`, ТП `http_work`; сидирование — `SystemDbInitializer` + `DbMigrator`. |
| `src/HB.Client.Tree/Program.cs:26-55`, `DemoSeeder.cs` | `--selftest`/`--demo` создают `HB_Primary_System` и ТП `primary` (`admin/admin123`) — удобно для ручного запуска `HB.Server`. |
| Окружение | Node v26.13.1, npm 11.20.0; Docker 29.10.1, Docker Compose v5.8.1. Актуальные пакеты: `react` 19.3.1, `antd` 6.7.4, `@ant-design/icons` 6.3.4, `vite` 8.4.5, `i18next` 27.2.16, `react-i18next` 18.0.4, `eslint-plugin-i18next` 6.1.5. Веб-проекта, `wwwroot`, Dockerfile, i18n-ресурсов и `.gitignore` в репозитории нет. |
| `.kilo/agents/frontend-specialist.md` | Есть агент под React/TS с правом правки `*.ts/*.tsx/*.css` — можно использовать для фронтенд-этапов. |

Особенности API, критичные для фронтенда:

1. `transactions` и `POST /api/accounts` возвращают **401** на доменные `HbException` (валидация), а не 400; клиент не должен принимать любой `401` за истёкшую сессию.
2. Часть админ-эндпоинтов не перехватывает `HbException` (например, `DELETE /api/admin/subjects/{id}`, `POST /api/admin/users`, `POST /api/admin/tablespaces`) — возможен `500` без JSON `{ error }`.
3. `POST /api/accounts/{id}/merge` возвращает int, `POST /api/accounts` и `POST /api/transactions` — id; `GET /api/report` принимает непрозрачный `path`, его нельзя собирать на клиенте.
4. Запросы с `Authorization` и `X-Hb-Tablespace` при cross-origin требуют CORS preflight (`OPTIONS`), поэтому CORS на `HB.Server` обязателен для отдельного хостинга.
5. Серверного HTTP-API для провайдеров курсов валют/настроек (`ICurrencySettingsService`) и создания новой базовой валюты `1.N` нет — эти возможности настольного клиента в веб-версию в текущем объёме не входят.
6. Push-уведомлений нет: после мутаций клиент сам инвалидирует запросы, плюс кнопки «Обновить».
7. Серверная локализация уже работает по `Accept-Language` (`HB.Server/Program.cs:47-52`): ошибки, `ReportNodeDto.Name`, `OlapResultDto.DimensionName`/поля приходят на языке запроса; без заголовка — `ru`. Клиент обязан передавать актуальный язык во всех запросах и использовать для выбора OLAP-отчёта стабильный `Code`/`code`, а не локализованный `DimensionName`; `Path` отчёта и `Code` не переводятся.

## Область изменений (scope)

**Входит:**

- новый фронтенд-проект `src/HB.Web/` (React + TS + Vite + antd);
- мультиязычность веб-клиента (ru/en): `i18next` + `react-i18next`, ресурсы `ru.json`/`en.json`, переключатель языка `System / Русский / English` с сохранением в `localStorage` и мгновенным применением, `Accept-Language` во всех запросах, локализация подписей перечислений/валидации/клиентских ошибок, форматирование чисел/дат по региональным настройкам браузера, тесты паритета ключей и перевода;
- использование существующего серверного контракта локализации (`Accept-Language`, `OlapResultDto.Code`/`/api/olap?code=`, локализованные `ReportNodeDto.Name`/`DimensionName`) без изменений сервера;
- отдельный Docker-образ фронтенда: `Dockerfile`, nginx-конфиг для SPA, скрипт рантайм-конфигурации `config.js`, `.dockerignore`, пример `docker-compose.yml`;
- изменения `src/HB.Server`: CORS-политика для web-клиента (`Cors:AllowedOrigins`), конфигурация для Development, тесты CORS;
- документация: `docs/adr/0035-web-thin-client.md`, обновление `docs/PROJECT-OVERVIEW.md`.

**Не входит:**

- домен, `HB.Application`, `HB.Infrastructure.*`, контракты и схема БД;
- `HB.Client` и `HB.Client.Tree`, legacy-решение — без изменений;
- серверная локализация (`HB.Localization`, middleware `Accept-Language`, перевод ошибок/подписей отчётов и OLAP) — уже реализована по `docs/plans/localization-plan.md` (ADR-0036) и находится в её scope; веб-клиент только использует контракт;
- раздача статики/SPA-fallback из `HB.Server`, `wwwroot`, MSBuild-сборка фронтенда в `HB.Server` — не нужны и не делаются;
- контейнеризация `HB.Server` и инфраструктуры БД (сервер разворачивается отдельно; при необходимости — отдельная задача);
- новые серверные эндпоинты под валютных провайдеров, базовую валюту, экспорт Excel, серверный пейджинг, push/WebSocket, logout-эндпоинт;
- языки кроме `ru` и `en`; перевод пользовательских данных (названия счетов/статей/контрагентов, комментарии, имена пользователей/ТП) и демо-данных; сложные правила плюрализации;
- смена модели аутентификации (остаются JWT в заголовке + `X-Hb-Tablespace`).

## Ключевые решения

### 1. Стек фронтенда

- React 19, TypeScript (strict), Vite 8, `react-router-dom` 7, Ant Design 6 + `@ant-design/icons` 6, `dayjs` (даты/локаль antd), `i18next` 27 + `react-i18next` 18 (см. п. 9).
- Серверное состояние — `@tanstack/react-query` 5: кэш, инвалидация после мутаций, `isPending`/`isError`, отмена запросов; ключи включают табличное пространство и язык (для серверно-локализованных данных).
- Тесты: Vitest + jsdom + `@testing-library/react` + `msw`; линт: ESLint (+ `typescript-eslint`, `react-hooks`, `react-refresh`, `i18next` для контроля хардкод-строк).
- UI на двух языках — русский и английский (`i18next`, ресурсы `ru`/`en`, ru — фолбэк); `ConfigProvider locale` переключается между `ruRU` и `enUS`, `dayjs` — `ru`/`en`.

### 2. UI-кит: Ant Design (`antd`) вместо NG-ZORRO

- NG-ZORRO — Angular-библиотека и в React-проекте неприменима; Ant Design — та же дизайн-система, React-реализация.
- Использовать: `Layout`/`Menu`, `Form`, `Table`, `Tree`, `DatePicker`/`RangePicker`, `Select`, `InputNumber`, `Modal`/`Drawer`, `Tabs`, `Descriptions`, `Tag`, `Result`/`Empty`, `Skeleton`, `Popconfirm`.
- Для `message`/`modal`/`notification` использовать `App.useApp()` (корректная работа темы и контекста antd).
- Тема: `ConfigProvider` с `theme.algorithm = defaultAlgorithm | darkAlgorithm`; токены бренда при необходимости согласовать с палитрой `HB.Client.Tree` (`Theming/HbThemePalette.cs`), но не обязательно в MVP.

### 3. Отдельный хостинг: сборка, рантайм-конфигурация, Docker

- Проект — `src/HB.Web/`, Node-проект **не входит** в `HB.Migration.sln` (решение остаётся .NET-only; `dotnet build/test` не требуют Node и Docker).
- Локальная сборка: `npm run build` → `src/HB.Web/dist` (никуда в репозиторий сервера не копируется).
- Dev-режим:
  - по умолчанию `npm run dev` (Vite, `http://localhost:5173`) + прокси `/api` → `http://localhost:60438` (HTTP-профиль из `src/HB.Server/Properties/launchSettings.json`), CORS не участвует;
  - альтернативно — прямой cross-origin: `VITE_API_BASE_URL=http://localhost:60438`, а в `HB.Server` в `Cors:AllowedOrigins` добавлен `http://localhost:5173` (этот путь проверяется тестами и на этапе 1).
- Прод-хостинг — самостоятельный Docker-образ:
  - multi-stage `Dockerfile`: стадия сборки на `node:24-alpine` (LTS; версию зафиксировать, `npm ci`, `npm run build`) → рантайм на `nginx:alpine` (версию зафиксировать) только со статикой `dist`;
  - `nginx`: SPA-fallback `try_files $uri $uri/ /index.html;`, долгий `Cache-Control: immutable` для `/assets/*` (хеши Vite), `no-cache`/`no-store` для `index.html` и `/config.js`, gzip, `server_tokens off`, `location = /healthz` (200), security-заголовки (`X-Content-Type-Options: nosniff`, `Referrer-Policy: no-referrer`, `X-Frame-Options: DENY`, CSP с `connect-src`, включающим origin API и `style-src 'unsafe-inline'` для antd cssinjs);
  - запуск от непривилегированного пользователя (например, образ `nginxinc/nginx-unprivileged` или настройка non-root в nginx-конфиге), порт 8080/80 — зафиксировать в Dockerfile/compose;
  - **рантайм-конфигурация API**: в `index.html` перед модулем приложения подключается `/config.js` (`<script src="/config.js"></script>`); в dev/локально это `public/config.js` с `window.__HB_CONFIG__ = { apiBaseUrl: "" }`, а в контейнере entrypoint-скрипт (`/docker-entrypoint.d/…`) формирует `/config.js` из переменной окружения `HB_API_BASE_URL` (`window.__HB_CONFIG__ = { apiBaseUrl: "<url>" }`); `src/config.ts` читает `window.__HB_CONFIG__?.apiBaseUrl`, затем `import.meta.env.VITE_API_BASE_URL`, затем `''` (same-origin); хвостовой `/` нормализуется. Один образ — разные окружения без пересборки;
  - CSP и `config.js` генерируются из `HB_API_BASE_URL` (entrypoint/шаблон nginx): при пустом значении — режим same-origin (reverse-proxy), при абсолютном URL — origin API попадает в `connect-src`;
  - `HB_API_BASE_URL=""` (пусто) означает same-origin-режим: тогда nginx может проксировать `/api/` на backend (`proxy_pass`), и CORS не нужен; это альтернативная топология, основная — прямой cross-origin с CORS;
  - артефакты: `src/HB.Web/Dockerfile`, `src/HB.Web/.dockerignore`, `src/HB.Web/nginx/default.conf.template`, `src/HB.Web/docker/40-hb-config.sh`, `src/HB.Web/docker-compose.yml` (сервис `web`, `HB_API_BASE_URL`, порт; пример для локального/прод-запуска);
  - пример запуска: `docker build -t hb-web:3.0 src/HB.Web`; `docker run --rm -p 8080:80 -e HB_API_BASE_URL=http://localhost:60438 hb-web:3.0`.
- HTTPS: в продакшене и фронтенд, и API — только по HTTPS (браузер блокирует mixed content); TLS-терминация — на уровне ingress/reverse-proxy хостинга, вне образа.

### 4. CORS в `HB.Server`

- Новая именованная политика `hb-web`:
  - origin'ы — только из конфигурации `Cors:AllowedOrigins` (массив; env `Cors__AllowedOrigins__0=http://localhost:8080`), точное совпадение; `*` и некорректные значения запрещены (fail-fast при старте, по аналогии с `JwtOptions`, ADR-0034);
  - `AllowAnyHeader()` (нужны `Authorization`, `X-Hb-Tablespace`, `Content-Type`), `AllowAnyMethod()` (`GET/POST/PUT/DELETE/OPTIONS`), `SetPreflightMaxAge(TimeSpan.FromMinutes(10))`;
  - **без** `AllowCredentials()` — аутентификация через `Authorization: Bearer`, cookies не используются;
  - middleware `app.UseCors("hb-web")` до `UseAuthentication`/эндпоинтов; при пустом списке origin'ов CORS не включается (same-origin/прокси-режим);
  - `appsettings.json`: `"Cors": { "AllowedOrigins": [] }`; `appsettings.Development.json`: `["http://localhost:5173", "http://localhost:8080"]`;
  - preflight `OPTIONS` обрабатывается CORS-middleware до авторизации и не требует JWT.
- `HB.Server` не раздаёт статику, `wwwroot` и SPA-fallback не добавляются.

### 5. Аутентификация, токены, табличное пространство

- Access-токен — только в памяти (`tokenStore`, вне React state); refresh — в `sessionStorage` (ключ `hb.refreshToken`, переживает F5 в той же вкладке); выбранное ТП, список ТП и имя пользователя — в `sessionStorage` (`hb.session`). «Запомнить меня» с `localStorage` — открытое решение (по умолчанию нет).
- Загрузка приложения: есть refresh → `POST /api/auth/refresh` → новая пара → декодировать payload access-токена (`sub`, `role`, `exp`) для UI → восстановить ТП; иначе `/login`.
- Вход: `POST /api/auth/login` → сохранить пару, роли, список ТП; если ТП одно — выбрать автоматически, если несколько — экран/модалка выбора, если пусто — сообщение и выход.
- `http.ts`:
  - базовый URL из `config.ts` (абсолютный URL API или `''`); `Authorization: Bearer <access>` для всех защищённых запросов;
  - `X-Hb-Tablespace` — для data-эндпоинтов (`/api/accounts*`, `/api/transactions*`, `/api/report`, `/api/olap`, `/api/balances`, `/api/base-currency`); для `/api/auth/*`, `/api/health`, `/api/admin/*` не обязателен;
  - при `401` — single-flight refresh (общий промис), повтор исходного запроса один раз; если refresh не удался (`401` от `/api/auth/refresh`) — очистка сессии и переход на `/login`; если повтор тоже `401` — показать `{ error }` как обычную ошибку **без** разлогина (см. п. 1 особенностей API); для `/api/auth/*` refresh не запускать;
  - ошибки: класс `ApiError { status, message, body }`, разбор `{ error }`, fallback `HTTP <status>`; `403` по ТП — сообщение и возврат к выбору ТП/перезагрузке списка ТП;
  - cross-origin: preflight и `Access-Control-Allow-Origin` обеспечивает `HB.Server`; на клиенте никаких `credentials`/cookies, только заголовки.
- Смена пароля: модалка (текущий/новый/подтверждение), `POST /api/auth/change-password` без ТП, замена пары токенов из ответа; остальные вкладки/сессии отваливаются при следующем запросе (штамп, ADR-0034) → refresh не удастся → `/login`.
- Выход — локальная очистка токенов и кэша React Query (серверного logout нет).
- Переключение ТП в шапке — обновление `hb.session`, `queryClient.clear()`, переход на корень раздела.
- Декодирование JWT на клиенте — только для UI (меню/маршруты `root`); настоящая проверка — на сервере.
- Безопасность: не логировать токены, не хранить access в storage, не подключать сторонние скрипты; заголовки безопасности/CSP выставляются nginx фронтенда (см. п. 3), `connect-src` должен разрешать origin API.

### 6. Типы и контракт API

- `src/HB.Web/src/api/types.ts` — ручное зеркало JSON-контракта: camelCase-поля, числовые enum-константы с комментариями-ссылками на `src/HB.Domain/*.cs` и `src/HB.Contracts/*.cs`, `OlapResultDto.code: string` (стабильный идентификатор отчёта), даты — ISO-строки, суммы — `number`.
- `labels.ts` — карты подписей `AccountKind`, `AccountDomain`, `OperationKind`, `HbOlapDetailLevel`, `HbOlapConsolidationFunction`, возвращающие **ключи i18n** (`enums.accountKind.group` и т. п.), а не русские литералы; компоненты переводят их через `t()`.
- Даты: отправлять `YYYY-MM-DD` для `start`/`end` (`/api/report`, `/api/olap`) и локальные `YYYY-MM-DDTHH:mm:ss` для `Transaction.date`, чтобы не было сдвига суток из-за UTC; отображение — `dayjs` с format-locale по региональным настройкам браузера (см. п. 9).
- Суммы: `decimal(18,4)` в пределах безопасного целого JS; ввод через `InputNumber` (`precision=4`, при необходимости `stringMode`), форматирование `Intl.NumberFormat(formatLocale)` по региональным настройкам браузера (см. п. 9).
- Синхронизация с сервером: в MVP — вручную + тесты MSW на форму ответов; опционально позже — `Microsoft.AspNetCore.OpenApi` + `openapi-typescript` (открытое решение).

### 7. Структура приложения и экраны

```
src/HB.Web/
  package.json, package-lock.json, vite.config.ts, tsconfig*.json, eslint.config.js, index.html
  Dockerfile, .dockerignore, docker-compose.yml
  nginx/default.conf.template, docker/40-hb-config.sh
  public/config.js               # window.__HB_CONFIG__ для dev/локальной сборки
  src/
    main.tsx, App.tsx, router.tsx, config.ts
    i18n/          index.ts, language.ts, locales/ru.json, locales/en.json, i18next.d.ts
    api/           types.ts, labels.ts, tokenStore.ts, http.ts, endpoints.ts, errors.ts
    auth/          AuthContext.tsx, RequireAuth.tsx, RequireRoot.tsx
    app/           AppLayout.tsx, ThemeProvider.tsx, LanguageSwitcher.tsx, ChangePasswordModal.tsx
    components/    ReportTree.tsx, AccountSelect.tsx, PeriodRangePicker.tsx, MoneyText.tsx, ErrorBoundary.tsx
    pages/         LoginPage.tsx, SelectTablespacePage.tsx, ExpensesPage.tsx, ProfitsPage.tsx,
                   TransactionsPage.tsx, AccountsPage.tsx, CurrencyPage.tsx, ReportsPage.tsx,
                   OlapPage.tsx, NotFoundPage.tsx
    pages/admin/   AdminLayout.tsx, AdminUsersPage.tsx, AdminTablespacesPage.tsx, AdminAclPage.tsx
    test/          setup.ts, msw/handlers.ts, server.ts
```

Маршруты: `/login`, `/select-tablespace`; защищённые: `/` → редирект на `/expenses`, `/expenses`, `/profits`, `/transactions`, `/accounts`, `/currency`, `/reports`, `/olap`, `/admin/*` (только при роли `root`), `*` → 404. Страницы — `React.lazy` + `Suspense` (SPA-роутинг поддерживается nginx-fallback'ом на `/index.html`). Все экраны работают через `useTranslation()`; пользовательские строки — только ключами i18n (см. п. 9), форматирование чисел/дат — по format-locale браузера.

| Экран | Эндпоинты | Содержание MVP |
|---|---|---|
| Вход / выбор ТП | `/api/auth/login` | Форма пользователь/пароль, ошибки `{ error }` (на языке из `Accept-Language`), выбор ТП из `tablespaces` (авто при одном), переход в приложение; компактный переключатель языка (System/Русский/English). |
| Шапка / оболочка | `/api/health` | `Layout` + сворачиваемый `Sider` с меню, версия из `/api/health`, селектор ТП, переключатели темы и языка, меню пользователя («Изменить пароль…» / `Change password…`, «Выйти» / `Sign out`), бейдж ролей. |
| Расходы | `/api/report`, `/api/accounts` (GET/POST), `/api/transactions` (POST/PUT/DELETE) | `ReportTree` с периодом (подписи узлов от сервера на языке запроса); форма расхода как в `AddExpenseForm`: дата, вид расхода (группа `Expense+Group`), наименование (существующая статья `Expense+Article` или новая — код по `ExpenseAccountCodes.NextArticleCode` дублируется в TS и покрывается тестом, затем `POST /api/accounts`), сумма > 0, валюта (счета `Currency` с `CurrencyCode`); кнопки «Сохранить»/«Сохранить и ещё» (`Save` / `Save and add more`); правка/удаление проводки листа (`OperationKind=None`, кредит — статья расхода). Создание групп/валют из формы — вне MVP. |
| Доходы | `/api/report`, `/api/accounts`, `/api/transactions` | Аналогично расходам для `AccountDomain.Profit`: дебет — статья дохода, кредит — валютный счёт. |
| Операции | `/api/transactions` (GET/POST/PUT/DELETE), `/api/accounts` | Таблица всех проводок с клиентскими фильтрами (период, счёт, вид операции, поиск), форма создания/правки с любым `OperationKind`, валютные счета/статьи в селектах, валидация `Amount > 0` и `DebitAccountId ≠ CreditAccountId`, удаление с подтверждением. |
| Счета | `/api/accounts` (GET/POST/GET id/PUT/DELETE), `/merge`, `/move` | Иерархия по `parentAccountId` (дерево/таблица), фильтры `domain`/`kind`, CRUD-форма (code, name, description, kind, domain, parent, currencyCode), для статей расходов — «Объединить с…» / `Merge…` и «Переместить в группу…» / `Move to group…`; показ ошибок ссылочной целостности (400). |
| Валюта | `/api/balances`, `/api/base-currency`, `/api/accounts`, `/api/transactions` | Таблица остатков, активная базовая валюта, список валютных счетов, форма валютной операции (`Purchase`/`Sale`/`Conversion`/`Denomination`): дата, дебет/кредит из валютных счетов, `Amount`, `Quantity`, комментарий; клиентская проверка деноминации (`1.x → 1.x`, разные `CurrencyCode`), отправка `POST /api/transactions`. |
| Отчёты | `/api/report` | Полное дерево отчёта с ленивой загрузкой узлов (opaque `path` передаётся без изменений; `name` локализуется сервером), период, суммы, обновление. |
| OLAP | `/api/olap` | Выбор уровня (`Year`/`Quarter`/`Month`), периода; каталог (`catalog=true`) с локализованным `DimensionName`; выбор отчёта запоминается по `code`, построение — `code=` (параметр `name` — только для совместимости); плоская таблица: колонки `rowFields + columnFields + pageFields + dataField` (подписи от сервера на языке запроса), значения из `rowHeaders`/`columnHeaders`/`pageHeaders`/`value` (как `OlapReportView.cs`), форматирование чисел по format-locale. |
| Администрирование | `/api/admin/*` | Вкладки: пользователи (создать/сбросить пароль/удалить), группы (создать/удалить), членство (добавить/удалить), табличные пространства (создать/удалить; предупреждение об удалении физической БД и ACL, ADR-0032), ACL (выдать/отозвать, `permissions=1`). Только `root`; сервер всё равно проверяет политику. |
| Смена пароля | `/api/auth/change-password` | Модалка: текущий/новый/подтверждение, обновление пары токенов, сообщение об успехе/ошибке. |

Общие элементы: `AccountSelect` (группировка по `domain`/`kind`, подпись `code — name`, для валютных — `currencyCode`), `MoneyText`, `PeriodRangePicker`, состояния загрузки/ошибки/пусто, подтверждения удаления, инвалидация `accounts`/`transactions`/`report`/`olap`/`balances` после мутаций. Все подписи — ключи i18n; строковые литералы в JSX запрещены (кроме данных/технических идентификаторов).

### 8. Тестирование

- Vitest + RTL + MSW: `config.ts` (приоритет `window.__HB_CONFIG__` → env → `''`, нормализация слэша), `http.ts`/`tokenStore` (single-flight refresh, повтор запроса, отсутствие разлогина на доменный 401, заголовки Bearer/`X-Hb-Tablespace`/`Accept-Language`, разбор `{ error }`), bootstrap сессии, смена пароля, переключение ТП; страницы — валидация форм, фильтры, вызовы merge/move, ленивая загрузка `ReportTree`, колонки OLAP по `code`, скрытие админки для не-`root`, сохранение темы и языка.
- i18n-тесты (подробнее в п. 9): паритет ключей и `{{placeholders}}` ru/en, резолвер `system|ru|en` (включая `de-DE` → `ru` и `languagechange`), мгновенное переключение (antd locale/dayjs/`html lang`/`title`/`hb.lang`), `Accept-Language` во всех запросах, инвалидация report/OLAP при смене языка, неизменность `Path`/`Code`, форматы чисел/дат не зависят от языка UI.
- `HB.Server.Tests`: preflight `OPTIONS` с разрешённым `Origin` → CORS-заголовки; запрещённый `Origin` → без `Access-Control-Allow-Origin`; фактический запрос с `Origin`; пустой список → CORS выключен; некорректный origin/`*` → fail-fast `BuildApp`; проверка, что `Accept-Language` от веб-клиента (в т.ч. на login/refresh) даёт локализованные ошибки/подписи (`ru`/`en`).
- Docker-смоук: сборка образа, запуск с `HB_API_BASE_URL`, проверка `/healthz`, `/config.js` (значение из env), `/` и deep-link `/reports`, заголовков кэширования/безопасности; ручной вход через контейнер против `HB.Server` с разрешённым origin; переключение ru/en в контейнере.
- Опционально (этап 8): Playwright-смоук против реального `HB.Server` и контейнера фронтенда (вход → выбор ТП → добавление расхода → отчёт → тема → смена языка → смена пароля; локализованные подписи отчёта/OLAP и `Path`/`Code` неизменны; refresh при коротком `Jwt:AccessTokenLifetime`; CORS с разрешённым origin контейнера).

### 9. Мультиязычность (ru/en)

- **Библиотека и ресурсы:** `i18next` 27 + `react-i18next` 18, без `i18next-browser-languagedetector` — собственный резолвер по правилам `HB.Localization`, чтобы поведение совпадало с desktop/сервером. Ресурсы — статические JSON/TS-модули `src/i18n/locales/ru.json` и `en.json` (ru — `fallbackLng`, `supportedLngs: ['ru', 'en']`, `load: 'languageOnly'`), ключи с неймспейсами по разделам: `common`, `auth`, `nav`, `accounts`, `transactions`, `expenses`, `profits`, `currency`, `reports`, `olap`, `admin`, `validation`, `enums`, `errors`. Типизация ключей — через `i18next` module augmentation (`CustomTypeOptions`/`resources`): отсутствующий ключ — ошибка TypeScript; при рантайм-пропуске — фолбэк на `ru` и предупреждение в dev.
- **Выбор и хранение языка:** `localStorage['hb.lang']` = `system` | `ru` | `en` (по умолчанию `system`), отдельно от `hb.theme` и `hb.session`. `system` разрешается по `navigator.languages`/`navigator.language`: первый тег `ru*` → `ru`, `en*` → `en`, иначе `ru` (продукт по умолчанию, как в `localization-plan.md`); в режиме `system` слушаем `window` `languagechange` и переключаем язык. Явные `ru`/`en` переопределяют систему. В запросы уходит короткий тег `Accept-Language: ru` или `en`.
- **Мгновенное переключение (SPA):** `i18n.changeLanguage` + `ConfigProvider locale` (`ruRU`/`enUS` из `antd/locale`), `dayjs.locale` (`ru`/`en`, импорт `dayjs/locale/ru` и `dayjs/locale/en`), `document.documentElement.lang`, `document.title`. Единый helper `setLanguage(preference)` обновляет всё согласованно и сохраняет выбор; переключатель «System / Русский / English» — в шапке приложения и компактно на экранах входа/выбора ТП. В отличие от WinForms (там язык применяется после перезапуска, см. `localization-plan.md`), web-клиент применяет язык сразу без перезагрузки — это осознанное отличие, зафиксировать в ADR-0035.
- **Что переводится:** все пользовательские строки React-компонентов (меню, заголовки, кнопки, колонки таблиц, подписи форм, placeholder'ы, tooltip'ы, подтверждения, уведомления, пустые/ошибочные состояния, `aria-label`), подписи перечислений `AccountKind`/`AccountDomain`/`OperationKind`/`HbOlapDetailLevel`/`HbOlapConsolidationFunction` (через `labels.ts` → ключи `enums.*`), сообщения клиентской валидации, клиентские ошибки (`ApiError` fallback для сети, `HTTP <status>`, истёкшей сессии). **Не переводятся:** данные пользователя (названия счетов/статей/контрагентов, комментарии, имена пользователей/ТП, содержимое отчётов), демо-данные. Бренд: ru — «Домашняя бухгалтерия HB», en — `HomeBuh`; терминология — строго по глоссарию `localization-plan.md` (Expenses/Income, Accounts, Transactions, Administration, …).
- **Серверный контракт (уже существует):** `http.ts` добавляет `Accept-Language: ru|en` (текущий разрешённый язык UI) во **все** запросы `/api/*`, включая `/api/auth/login`, `/api/auth/refresh`, `/api/auth/change-password`, `/api/admin/*`, `/api/health`. `HB.Server` (`Program.cs:47-52`) локализует `{ error }`, подписи отчётов (`ReportNodeDto.Name`) и OLAP (`DimensionName`, `RowFields`/`ColumnFields`/`DataField`) на языке запроса; серверные ошибки показываются как есть (клиент их повторно не переводит; если сервер вернул нелокализованный текст — он отображается как есть).
- **Смена языка и серверные данные:** React Query-ключи для `/api/report` и `/api/olap` включают язык (`[lang, tablespace, ...]`) и/или при смене языка вызывается `invalidateQueries` для этих запросов — подписи перезапрашиваются на новом языке. `path` и `code` — стабильные идентификаторы, не зависящие от языка; тест «сменили язык → `Path`/`Code` те же, `Name` другой».
- **OLAP:** `OlapResultDto.code` — стабильный идентификатор отчёта; каталог показывается по локализованному `DimensionName`, выбор запоминается по `code`; запрос данных — `/api/olap?...&code=<code>` (`name` — только совместимость). `ReportTree` работает с opaque `path` без изменений.
- **Форматы чисел и дат:** наследуем решение `localization-plan.md` — форматирование следует региональным настройкам браузера/ОС (`navigator.language`/`Intl` default locale) и не зависит от языка UI. `MoneyText` использует `Intl.NumberFormat(formatLocale, ...)`, `PeriodRangePicker`/`DatePicker` — явный `format` и `formatLocale`; календарь и placeholder'ы antd — по языку UI. Ввод сумм — `InputNumber` с `decimalSeparator`/парсингом по `formatLocale`. Тесты «en UI + ru-RU форматы» и «ru UI + en-US форматы».
- **Контроль хардкод-строк:** ESLint-правило `i18next/no-literal-string` (или аналог) для `src/pages`, `src/components`, `src/app`, `src/auth` с allowlist для технических идентификаторов/данных; чек-лист ревью «новая пользовательская строка → ключ в `ru.json` и `en.json`».
- **Тесты:** паритет ключей ru/en (одинаковый набор ключей, непустые значения, одинаковый набор `{{placeholders}}`), резолвер (`system` при `ru-RU`/`en-US`/`de-DE`, явные `ru`/`en`, `languagechange`), мгновенное переключение (antd locale, `document.lang`, `title`, `hb.lang`), `Accept-Language` в MSW-запросах (login/refresh/данные/админка), инвалидация report/OLAP при смене языка, подписи enum/валидации в en, форматирование независимо от языка UI.

## Этапы реализации

### Этап 0. Каркас `src/HB.Web`

- Создать проект: `package.json` со скриптами `dev`, `build`, `preview`, `lint`, `typecheck`, `test`, `test:e2e`; `vite.config.ts` (плагин React, прокси `/api`, `build.outDir: 'dist'`), `tsconfig.json` (strict), ESLint (включая `i18next/no-literal-string`), Vitest-конфиг, `index.html` (`lang="ru"`, заголовок «Домашняя бухгалтерия HB 3.0», подключение `/config.js`), `public/config.js`, `src/config.ts`.
- Зависимости: `react`, `react-dom`, `react-router-dom`, `antd`, `@ant-design/icons`, `dayjs`, `@tanstack/react-query`, `i18next`, `react-i18next`; dev — `typescript`, `vite`, `@vitejs/plugin-react`, ESLint-пакеты (+ `eslint-plugin-i18next`), `vitest`, `jsdom`, `@testing-library/react`, `@testing-library/jest-dom`, `msw`.
- Каркас i18n: `src/i18n/index.ts` (инициализация `i18next`: `resources` из `ru.json`/`en.json`, `fallbackLng: 'ru'`, `supportedLngs: ['ru', 'en']`, `load: 'languageOnly'`, `interpolation.escapeValue: false`), `language.ts` (резолвер `system|ru|en` по `navigator.languages` с откатом на `ru`, `setLanguage`, подписка на `languagechange`), `i18next.d.ts` (типизация ключей), стартовые `locales/ru.json`/`en.json`.
- `main.tsx`/`App.tsx`: `ConfigProvider` (`locale` по языку — `ruRU`/`enUS`, тема), `AntdApp`, `QueryClientProvider`, `AuthProvider`, роутер; синхронизация `dayjs.locale`, `document.documentElement.lang`, `document.title`; заглушка главной страницы.
- Проверка: `npm ci`, `npm run dev`, `npm run build` (появляется `dist/index.html`), `npm run lint`, `npm run typecheck`, `npm run test` (включая тест паритета ключей ru/en и резолвера языка).

### Этап 1. CORS в `HB.Server` и Docker-упаковка фронтенда

- `src/HB.Server`: `CorsOptions` (чтение/валидация `Cors:AllowedOrigins`), регистрация политики `hb-web`, `app.UseCors("hb-web")` до аутентификации; `AllowAnyHeader` покрывает `Authorization`, `Content-Type`, `X-Hb-Tablespace`, `Accept-Language`; `appsettings.json` (`"Cors": { "AllowedOrigins": [] }`) и `appsettings.Development.json` (`http://localhost:5173`, `http://localhost:8080`).
- `tests/HB.Server.Tests`: тесты preflight (в т.ч. `Access-Control-Request-Headers: authorization,x-hb-tablespace,accept-language`)/фактических запросов/запрещённого origin/пустой конфигурации/fail-fast.
- `src/HB.Web`: `Dockerfile` (multi-stage node → nginx), `.dockerignore`, `nginx/default.conf.template` (SPA-fallback, кэш, gzip, security-заголовки, `/healthz`), `docker/40-hb-config.sh` (генерация `/config.js` и CSP `connect-src` из `HB_API_BASE_URL`), `docker-compose.yml` (сервис `web`, проброс порта, env).
- Проверка: `dotnet build HB.Migration.sln`, `dotnet test HB.Migration.sln`; `docker build -t hb-web:3.0 src/HB.Web`; запуск контейнера с `HB_API_BASE_URL=http://localhost:60438` и `HB.Server` с `Cors__AllowedOrigins__0=http://localhost:8080`; вход в приложение из контейнера, deep-link, preflight.

### Этап 2. API-слой, типы, аутентификация

- `api/types.ts`, `api/labels.ts` (ключи `enums.*` вместо русских литералов), `api/tokenStore.ts`, `api/http.ts`, `api/endpoints.ts`, `api/errors.ts`; `auth/AuthContext.tsx`, `RequireAuth.tsx`, `RequireRoot.tsx`.
- Реализовать single-flight refresh/retry, прикрепление заголовков (`Authorization`, `X-Hb-Tablespace`, `Accept-Language` из `src/i18n/language.ts`), разбор ошибок (серверный `{ error }` — как есть; клиентский fallback — через i18n), bootstrap по refresh-токену, декодирование JWT, базовый URL из `config.ts`; в `types.ts` — `OlapResultDto.code`, в `endpoints.ts` — запрос OLAP по `code`.
- Тесты (MSW): refresh/повтор, неуспешный refresh → выход, доменный 401, заголовки (включая `Accept-Language` на login/refresh/данных/админке), bootstrap, `changePassword` обновляет пару; приоритет источников `apiBaseUrl`; ключи report/OLAP включают язык.

### Этап 3. Оболочка, вход, выбор ТП, темы, язык, смена пароля

- `LoginPage`, `SelectTablespacePage`, `AppLayout` (меню, шапка, селектор ТП, версия, пользователь), `ThemeProvider` (`hb.theme` в `localStorage`, `matchMedia` для «системной», `darkAlgorithm`/`defaultAlgorithm`), `LanguageSwitcher` (`System`/`Русский`/`English` в шапке и на экранах входа/выбора ТП; мгновенное переключение + сохранение `hb.lang`), `ChangePasswordModal`, выход.
- Синхронизация языка: `i18n.changeLanguage` + `ConfigProvider locale` (`ruRU`/`enUS`) + `dayjs.locale` + `document.documentElement.lang` + `document.title`; при смене языка — инвалидация серверно-локализованных запросов.
- Тесты: валидация входа, выбор/автовыбор ТП, тема и её сохранение, скрытие админ-пункта, смена пароля, мгновенное переключение ru↔en (подписи, antd locale, `html lang`, `title`, `hb.lang`), сохранение языка между сессиями.

### Этап 4. Счета и операции

- `AccountsPage`: иерархия, фильтры, CRUD, merge/move, ошибки; `TransactionsPage`: таблица, фильтры, общий редактор проводки; общие `AccountSelect`, `MoneyText`, `PeriodRangePicker`.
- Все подписи/колонки/placeholder'ы/валидация/подтверждения — через `t()`; подписи enum — через `labels.ts` → `enums.*`; форматирование сумм/дат — по format-locale браузера.
- Инвалидация кэша после мутаций; тесты компонентов/форм и MSW (включая выборочные проверки в `en`).

### Этап 5. Сценарные страницы

- `ReportTree`, `ExpensesPage` (форма расхода, «Сохранить и ещё», правка/удаление, создание статьи с кодом по правилу `ExpenseAccountCodes`), `ProfitsPage`, `CurrencyPage`, `ReportsPage`, `OlapPage`.
- `ReportTree` и `OlapPage` используют локализованные сервером имена и стабильные `path`/`code`; при смене языка данные перезапрашиваются (ключи включают `lang`); `OlapPage` выбирает отчёт по `code`.
- Тесты: правило `NextArticleCode`, форма расхода, ленивая загрузка дерева, плоская таблица OLAP, `Path`/`Code` неизменны при смене языка, строки в `en`.

### Этап 6. Администрирование

- `AdminLayout` + вкладки пользователей/групп/членства/ТП/ACL, подтверждения, предупреждение об удалении ТП, обработка 400/403/500; все строки — через i18n, серверные ошибки — на языке из `Accept-Language`.
- Тесты: доступ только для `root`, вызовы API, подтверждения.

### Этап 7. Полировка, документация, проверка

- `ErrorBoundary`, пустые/загрузочные состояния, `React.lazy` для страниц, адаптивность (сворачиваемый `Sider`, горизонтальный скролл таблиц), проверка размера бандла и заголовков контейнера.
- Проверка i18n-гигиены: `npm run lint` с `i18next/no-literal-string` (хардкод-строки в UI-компонентах отсутствуют), паритет ключей/подстановок ru/en, визуальная проверка английской вёрстки (длинные подписи в кнопках/колонках/меню при 100 % и 125 %, отсутствие обрезки/переполнения).
- `docs/adr/0035-web-thin-client.md`: стек, antd вместо NG-ZORRO, отдельный хостинг и Docker (nginx, рантайм-конфигурация `HB_API_BASE_URL`, CSP/HTTPS), CORS-политика `HB.Server`, хранение токенов, типы, **мультиязычность** (i18next, мгновенное переключение в SPA, `hb.lang`, `Accept-Language`, форматы по региональным настройкам браузера, `code` для OLAP, отличие от desktop-правила «после перезапуска», ссылка на `localization-plan.md`/ADR-0036), ограничения (нет push, нет серверного logout, токены в `sessionStorage`, отсутствующие HTTP-эндпоинты, нет контейнеризации сервера).
- `docs/PROJECT-OVERVIEW.md`: новый раздел о веб-клиенте (включая i18n), строка ADR-0035 в индексе, команды проверки, ограничения.
- Ручной чек-лист (ниже).

### Этап 8 (опционально). Playwright E2E

- Конфиг Playwright (Chromium); проверка против контейнера фронтенда и `HB.Server` с изолированной LocalDB; сидирование — через выделенный helper или существующий `DemoSeeder`-сценарий.
- Сценарии: вход → выбор ТП → добавление/правка/удаление расхода → отчёт → переключение темы → переключение ru/en → смена пароля → истечение access-токена и silent refresh; проверка, что при смене языка подписи отчёта/OLAP меняются, а `Path`/`Code` — нет; локализованные ошибки сервера; CORS preflight; проверка 403 при смене ТП/ACL.

## Проверка

Автоматически:

```
cd src/HB.Web
npm ci
npm run lint
npm run typecheck
npm run test
npm run build
docker build -t hb-web:3.0 .
cd ../..
dotnet build HB.Migration.sln -v minimal
dotnet test HB.Migration.sln --no-build --no-restore -v minimal
```

Ручной запуск (backend + контейнер фронтенда):

```
dotnet run --project src/HB.Client.Tree --no-build -- --selftest   # сиды: HB_Primary_System / primary / admin/admin123
$env:Jwt__Key = "<ключ >= 32 байт>"
$env:Cors__AllowedOrigins__0 = "http://localhost:8080"
dotnet run --project src/HB.Server --urls http://localhost:60438

docker run --rm -p 8080:80 -e HB_API_BASE_URL=http://localhost:60438 hb-web:3.0
# открыть http://localhost:8080/
```

Dev без Docker: `cd src/HB.Web; npm run dev` → `http://localhost:5173` (прокси `/api` → `http://localhost:60438`).

Ручной чек-лист:

- вход `admin/admin123` через контейнер `http://localhost:8080`, выбор ТП `primary`, перезагрузка страницы сохраняет сессию (refresh), выход;
- CORS: запросы с `Origin: http://localhost:8080` получают `Access-Control-Allow-Origin`; с чужого origin — нет; preflight `OPTIONS` для `Authorization`/`X-Hb-Tablespace` успешен;
- контейнер: `/config.js` соответствует `HB_API_BASE_URL`, `/healthz` → 200, deep-link `/reports` открывает SPA, неизвестный путь — SPA, `/assets/*` кэшируются;
- смена пароля инвалидирует другие сессии/вкладки; неверный текущий пароль → ошибка;
- все разделы меню: загрузка, пустые состояния, ошибки сервера (например, удаление используемого счёта);
- добавление расхода с новой статьей и существующей, «Сохранить и ещё», правка/удаление; суммы совпадают с настольным клиентом;
- отчёты и OLAP с периодом и без, ленивая загрузка узлов, суммы/форматирование;
- администрирование доступно только `root`; создание/удаление пользователя, группы, членства, ТП, ACL;
- смена ТП в шапке сбрасывает данные и перезагружает разделы; недоступное ТП → сообщение;
- темы «Светлая/Тёмная/Системная» сохраняются, системная реагирует на смену темы ОС;
- язык: переключатель `System / Русский / English` на экране входа и в шапке; переключение мгновенное (меню, кнопки, подписи enum, валидация, antd locale, `<html lang>`, `title`), выбор сохраняется после перезагрузки; `System` следует языку браузера с откатом на `ru`; после смены языка подписи отчёта/OLAP перезапрашиваются и меняются, а `path`/`code` остаются прежними; ошибки сервера приходят на выбранном языке; форматы чисел/дат следуют региональным настройкам браузера независимо от языка UI; английская вёрстка без обрезки подписей;
- узкая ширина окна: меню сворачивается, таблицы прокручиваются;
- оба хоста в продакшене по HTTPS (нет mixed content).

## Риски и решения

| Риск | Решение |
|---|---|
| Ошибка настройки CORS (wildcard, неверные заголовки, preflight) | Именованная политика `hb-web`, точные origin'ы из `Cors:AllowedOrigins`, запрет `*`, fail-fast, тесты preflight/запрещённого origin; `AllowAnyHeader` + `SetPreflightMaxAge` |
| Отдельный origin и HTTPS/mixed content | В продакшене оба хоста только HTTPS; TLS на ingress; `connect-src` CSP генерируется из `HB_API_BASE_URL` |
| Утечка/устаревание рантайм-конфигурации (`config.js`) | Генерация при старте контейнера из env, `no-store` для `/config.js`, проверка в Docker-смоуке; альтернатива — build-time `VITE_API_BASE_URL` |
| SPA-роутинг за nginx (404 на deep-link) | `try_files $uri $uri/ /index.html;`, проверка `/reports` в чек-листе |
| Кэширование `index.html` со старыми хешами ассетов | `index.html`/`config.js` — `no-cache`/`no-store`, `/assets/*` — `immutable` |
| Невоспроизводимая Docker-сборка | Зафиксировать версии базовых образов (node LTS/nginx), `package-lock.json` + `npm ci`, `.dockerignore` |
| nginx под root / лишние права | Непривилегированный образ или non-root конфиг, порт 8080, минимум файлов в образе |
| `401` на доменных ошибках транзакций/создания счетов | Refresh-повтор один раз, затем показ `{ error }` как обычной ошибки; разлогин только при неудачном `/api/auth/refresh` |
| `500` без `{ error }` в части админ-эндпоинтов | Показывать `HTTP 500` + понятное сообщение; унификация ошибок сервера — отдельной задачей |
| Расхождение ручных TS-типов с C#-контрактом (числовые enum, camelCase) | Централизовать в `types.ts`/`labels.ts` со ссылками на исходники; MSW-тесты; опционально OpenAPI-генерация позже |
| Гонка при создании статьи расхода на клиенте (уникальность `Code`) | Показывать ошибку сервера и обновлять список счетов; в перспективе — серверный find-or-create |
| Безопасность токенов в браузере | Access только в памяти, refresh в `sessionStorage`, CSP/security-заголовки nginx, без сторонних скриптов; `localStorage` — только по явному выбору |
| Refresh-токены не отзываются по одному (ADR-0034) | Принять как свойство модели: смена/сброс пароля инвалидирует все сессии; выход — локальный |
| Сдвиг дат из-за UTC | Отправлять `YYYY-MM-DD` для фильтров и локальные даты без `Z` для проводок; `dayjs` без `toISOString()` |
| Большие объёмы проводок (GET возвращает всё) | Клиентские фильтры в MVP; серверный пейджинг — в бэклог |
| Несовместимость версий React 19 / antd 6 / Vite 8 | Проверить на этапе 0, зафиксировать `package-lock.json`, не обновлять мажоры в процессе |
| Расхождение тёмной темы antd с палитрой настольного клиента | Настраиваемые токены `ConfigProvider`; визуальная сверка на этапе 7 |
| Хардкод-строки и пропущенные ключи перевода | Типизированные ключи i18next, `fallbackLng: 'ru'`, паритетный тест ru/en (ключи + `{{placeholders}}`), ESLint `i18next/no-literal-string`, чек-лист ревью |
| Серверно-локализованные подписи закэшированы после смены языка | Ключи React Query для `/api/report`/`/api/olap` включают язык и/или инвалидация при смене языка; не кэшировать локализованные имена вне языка |
| Локализованное имя использовано как идентификатор (OLAP) | Использовать стабильный `OlapResultDto.Code` и `code=` в `/api/olap`; `name=DimensionName` не передавать; `ReportNodeDto.Path` — opaque; тесты неизменности `Path`/`Code` при смене языка |
| Расхождение форматов при «en UI + ru-регион» | Форматы чисел/дат — по региональным настройкам браузера (как в `localization-plan.md`), календарь/placeholder'ы antd — по языку UI; явный `format`/`formatLocale`; тесты обоих сочетаний |
| Рассинхрон antd locale, dayjs, i18next и `document.lang` | Единый `setLanguage` обновляет всё согласованно; тест «переключение ru↔en» |
| Смешение языка UI и форматов / неполный перевод после смены языка | Все строки — только через `t()`; `System` слушает `languagechange`; тесты в `en` на ключевых экранах |
| Длинные английские подписи ломают вёрстку | Адаптивный `Sider`, горизонтальный скролл таблиц, `AutoSize`-подход для кнопок, визуальная проверка en при 100/125 % |
| Сервер старой версии без локализации | Клиент передаёт `Accept-Language` всегда; нелокализованные серверные тексты показываются как есть, клиентские строки всё равно локализованы |

## Открытые решения (подтвердить до реализации)

1. **Хранение refresh-токена:** `sessionStorage` по умолчанию (рекомендуется) или «Запомнить меня» с `localStorage`?
2. **Объём первого релиза:** только «вход → расходы/доходы → отчёты → счета» (остальное этапами) или сразу все разделы, включая админку и OLAP?
3. **Создание статей/групп/валют из формы расхода:** разрешать новую статью с клиентской генерацией кода (рекомендуется для паритета с настольным клиентом) или только выбор существующих?
4. **Playwright E2E:** включать в текущую работу (этап 8) или отложить? Если включать — какой способ сидирования тестовой БД предпочтителен (отдельный helper/LocalDB или существующий `DemoSeeder`)?
5. **OpenAPI-генерация типов:** оставить ручные типы в MVP (рекомендуется) или добавить `Microsoft.AspNetCore.OpenApi` + `openapi-typescript` сразу?
6. **Унификация HTTP-кодов ошибок сервера** (401 → 400 для доменных ошибок, обработка `HbException` в админ-эндпоинтах): делать в рамках этой работы или отдельной задачей?
7. **Сетевая топология:** прямой cross-origin (фронтенд-контейнер ходит на API по абсолютному URL, CORS на `HB.Server` — рекомендуется под «отдельный хостинг») или nginx-прокси `/api` на фронтенд-контейнере (same-origin, CORS не нужен, но нужна сетевая связность контейнеров)?
8. **Конфигурация адреса API:** рантайм `HB_API_BASE_URL` через `config.js` (рекомендуется — один образ на окружения) или build-time `VITE_API_BASE_URL` (отдельный образ на окружение)?
9. **Docker-поставка:** только `Dockerfile` + пример `docker-compose.yml` с сервисом фронтенда (рекомендуется) или compose со всем стеком (фронтенд + `HB.Server`); требуется ли деплой под подпутём (`/hb/`) вместо корня?
10. **Переключатель языка на экране входа:** компактный переключатель на экранах входа/выбора ТП **и** в шапке (рекомендуется для web — мгновенное переключение) или только в шапке после входа (паритет с WinForms, где на форме входа переключателя нет)?
11. **Форматы чисел/дат:** по региональным настройкам браузера/ОС независимо от языка UI (рекомендуется — наследует решение `localization-plan.md`) или по выбранному языку UI (проще, но расходится с desktop)?
12. **Формат ресурсов перевода:** JSON-файлы `ru.json`/`en.json` с неймспейсами по разделам (рекомендуется) или TS-модули (типизация без генерации); нужен ли `i18next-parser` для извлечения ключей?
