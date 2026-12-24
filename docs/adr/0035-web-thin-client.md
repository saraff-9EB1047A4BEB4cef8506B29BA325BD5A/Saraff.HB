# ADR-0035: Тонкий веб-клиент HB.Web (React + TypeScript + Vite + Ant Design, отдельный Docker-хостинг, ru/en)

- Статус: принято
- Дата: 2026-12-22
- Связано: ADR-0008 (HTTP-адаптер), ADR-0009/0034 (JWT и табличные пространства), ADR-0036 (локализация), план `docs/plans/web-ui-plan.md`
- Дополнения в коде: `src/HB.Web/`, `src/HB.Server/{Program.cs,CorsOptions.cs,appsettings*.json}`, `tests/HB.Server.Tests/CorsTests.cs`

## Контекст

`HB.Server` предоставляет HTTP API с JWT-аутентификацией, refresh-токенами, заголовком `X-Hb-Tablespace`, локализацией по `Accept-Language` (ADR-0036) и стабильными ключами отчётов/OLAP (`path`, `code`). Настольный клиент `HB.Client.Tree` покрывает основные сценарии учёта, но не доступен из браузера и не подходит для тонкого рабочего места. Требовался веб-клиент без изменения домена и бизнес-логики, с отдельным хостингом (Docker) и поддержкой русского и английского языков.

План — `docs/plans/web-ui-plan.md` (вариант 1: React + TypeScript + Vite; NG-ZORRO неприменим к React, использован Ant Design — та же дизайн-система).

## Решения

### 1. Проект, стек и инструменты

- Новый проект `src/HB.Web/` (Node-проект, **не входит** в `HB.Migration.sln`; решение остаётся .NET-only, `dotnet build/test` не требуют Node).
- React 19.3.1, TypeScript 5.9 (strict), `react-router-dom` 7, Ant Design 6 + `@ant-design/icons` 6, `@tanstack/react-query` 5, `dayjs`, `i18next` 27 + `react-i18next` 18.
- Сборка/тесты: Vite 7.3.8, Vitest 4.1.12, `@vitejs/plugin-react` 5.2.0, jsdom, Testing Library, MSW 2. Мажорные версии Vite 8/Vitest 5 из плана отложены отдельно; в `package-lock.json` зафиксированы фактические версии.
- ESLint 9 (flat config) + `typescript-eslint` + `eslint-plugin-i18next` (правило `i18next/no-literal-string` для JSX-текста); скрипты `dev`, `build`, `preview`, `lint`, `typecheck`, `test`.
- Vite/Vitest разбирают путь проекта как URL и ломаются, если в пути есть `#` (рабочая папка `C#`). Скрипты `dev/build/preview/test` запускаются через `scripts/run-vite.mjs`: на Windows при наличии `#` в пути ближайший чистый предок монтируется свободной буквой диска через `subst`, туда же разрешается entry-скрипт инструмента; в `vite.config.ts`/`vitest.config.ts` включён `resolve.preserveSymlinks`. На путях без `#` и в Linux-контейнере скрипт просто запускает инструмент напрямую.

### 2. Отдельный хостинг и Docker

- `HB.Server` **не раздаёт** статику и не делает SPA-fallback; фронтенд — самостоятельный Docker-образ.
- `src/HB.Web/Dockerfile`: multi-stage `node:24-alpine` (сборка `npm ci && npm run build`) → `nginxinc/nginx-unprivileged:1.29-alpine` (non-root, пользователь 101, порт 8080).
- `nginx/default.conf.template`: SPA-fallback `try_files $uri $uri/ /index.html`, `immutable`-кэш для `/assets/*`, `no-store` для `/config.js`, `no-cache` для `index.html`, gzip, `/healthz`, включение security-заголовков из `/etc/nginx/snippets/hb-security-headers.conf`.
- `docker/40-hb-config.sh` (entrypoint nginx) при старте контейнера формирует:
  - `/usr/share/nginx/html/config.js` — `window.__HB_CONFIG__ = { apiBaseUrl: "<HB_API_BASE_URL>" }`;
  - CSP: `default-src 'self'; script-src 'self'; style-src 'self' 'unsafe-inline'` (нужно antd cssinjs), `img-src 'self' data:; font-src 'self' data:; connect-src 'self' <origin API>; frame-ancestors 'none'; base-uri 'self'; form-action 'self'`, а также `X-Content-Type-Options`, `Referrer-Policy`, `X-Frame-Options: DENY`.
- `HB_API_BASE_URL` — адрес API **с точки зрения браузера**; один и тот же образ разворачивается в разных окружениях без пересборки. Пустое значение — same-origin-режим: при заданном `HB_API_UPSTREAM` nginx-скрипт `40-hb-config.sh` генерирует `location /api/` с `proxy_pass` на этот upstream, поэтому Web UI доступен с внешних адресов браузера без CORS и без привязки к имени хоста. `src/config.ts` выбирает `window.__HB_CONFIG__.apiBaseUrl` → `import.meta.env.VITE_API_BASE_URL` → `''` и нормализует хвостовой `/`.
- `src/HB.Web/docker-compose.yml` — пример запуска `web`-сервиса с пробросом `8080:8080` и `HB_API_BASE_URL`; `.dockerignore`, `.gitignore`, краткий `README.md`.
- В продакшене оба хоста (фронтенд и API) — только HTTPS (иначе mixed content); TLS-терминация — на ingress/reverse-proxy.

### 3. CORS в `HB.Server`

- `CorsOptions` (`src/HB.Server/CorsOptions.cs`): читает `Cors:AllowedOrigins` (массив), валидирует fail-fast каждый origin (только абсолютный `http/https` без пути, query, fragment и `*`, нормализует до `scheme://authority`, убирает дубликаты) и флаг `Cors:AllowAnyOrigin` (для доступа с произвольных внешних адресов; безопасно, т.к. `AllowCredentials` не используется и токены идут в `Authorization`).
- Именованная политика `hb-web` (регистрируется и включается только при непустом списке): `WithOrigins(...)`, `AllowAnyHeader()` (покрывает `Authorization`, `Content-Type`, `X-Hb-Tablespace`, `Accept-Language`), `AllowAnyMethod()`, `SetPreflightMaxAge(10 минут)`, **без** `AllowCredentials()` (токены в заголовке, cookies не используются).
- `app.UseCors("hb-web")` подключён после middleware локализации и до `UseAuthentication`/эндпоинтов; preflight `OPTIONS` обрабатывается без JWT.
- `appsettings.json`: `"Cors": { "AllowedOrigins": [] }` (CORS выключен по умолчанию); `appsettings.Development.json`: `http://localhost:5173`, `http://localhost:8080`.
- `tests/HB.Server.Tests/CorsTests.cs` (8 тестов): preflight с `authorization,x-hb-tablespace,accept-language` и `Access-Control-Max-Age`, фактический запрос с разрешённым origin, запрещённый origin без заголовка, пустой список — CORS выключен, fail-fast для `*`/пути/`ftp`/мусора.

### 4. Аутентификация, токены, табличное пространство

- Access-токен хранится только в памяти (`tokenStore`), refresh — в `sessionStorage` (`hb.refreshToken`), сессия (`userName`, `roles`, `tablespaces`, `tablespace`) — в `sessionStorage` (`hb.session`). Идентификатор и роли после перезагрузки берутся из payload access-токена (`sub`, `role`, `exp`), как в ADR-0034.
- При загрузке приложения: есть refresh → `POST /api/auth/refresh` (single-flight), восстановление сессии; ошибка refresh → очистка и `/login`.
- Вход: `POST /api/auth/login`; один доступный ТП выбирается автоматически, несколько — экран выбора (`/select-tablespace`), ноль — сообщение и выход. Смена ТП в шапке сохраняет `hb.session` и очищает кэш React Query.
- `http.ts`: `Accept-Language: ru|en` во всех запросах `/api/*` (включая login, refresh, change-password, admin, health); `Authorization: Bearer`; `X-Hb-Tablespace` — только для эндпоинтов данных (`/api/accounts*`, `/api/transactions*`, `/api/report`, `/api/olap`, `/api/balances`, `/api/base-currency`), не для `/api/auth/*`, `/api/health`, `/api/admin/*`.
- `401`: однократный single-flight refresh (общий промис для конкурентных запросов) и повтор исходного запроса; неуспешный refresh → `SessionExpiredError`, очистка сессии и выход через зарегистрированный обработчик. Повторный `401` (доменные ошибки транзакций/создания счетов) показывается как обычная ошибка `{ error }` **без** разлогина; refresh не запускается для `/api/auth/login` и `/api/auth/refresh`.
- Ошибки: `ApiError { status, message, body }`, разбор `{ error }`, локализованный fallback `errors.httpStatus`/`errors.network`; `change-password` заменяет пару токенов; выход — локальная очистка (серверного logout нет, ADR-0034).

### 5. Контракт API и типы

- `src/HB.Web/src/api/types.ts` — ручное зеркало JSON-контракта: camelCase, числовые enum-значения `AccountKind`, `AccountDomain`, `OperationKind`, `HbOlapDetailLevel`, `HbOlapConsolidationFunction` со ссылками на `src/HB.Domain`; `OlapResultDto.code`.
- Отчёты: `ReportNodeDto.path` передаётся как opaque-строка без изменений; OLAP: выбор и запрос — по стабильному `code` (`/api/olap?...&code=...`), `name` не используется; подписи (`DimensionName`, `RowFields`, `ColumnFields`, `DataField`, `ReportNodeDto.Name`) локализуются сервером по `Accept-Language`.
- Даты: `YYYY-MM-DD` для `start`/`end` и локальные `YYYY-MM-DDTHH:mm:ss` (без UTC-сдвига) для `Transaction.date`. Суммы: `InputNumber` (до 4 знаков), форматирование/ввод по региональным настройкам браузера (`navigator.language`), независимо от языка UI.
- `nextArticleCode` повторяет правило `ExpenseAccountCodes.NextArticleCode` (`<код группы>.<N>`, регистронезависимая проверка дубликатов) и покрыт модульным тестом; при гонке сервер вернёт ошибку уникальности.

### 6. Экраны

- Оболочка: `Layout` + сворачиваемый `Sider`, шапка с версией из `/api/health`, селектором ТП, переключателями языка и темы (`system`/`light`/`dark`, `hb.theme` в `localStorage`, `matchMedia` для системной темы), меню пользователя («Изменить пароль…», «Выйти»). Пункт «Администрирование» и маршруты `/admin/*` — только при роли `root` (`RequireRoot`, серверная проверка сохраняется).
- Страницы (ленивые `React.lazy` + `Suspense`): «Расходы» (дерево отчёта `expenses`, список расходов за период, форма с выбором/созданием статьи в выбранной группе, «Сохранить и ещё», правка/удаление), «Доходы» (`profits`, статьи дохода выбираются из существующих), «Операции» (таблица всех проводок, клиентские фильтры, редактор любого `OperationKind`), «Счета» (иерархия по `parentAccountId`, фильтры, CRUD, merge/move статей расходов), «Валюта» (остатки, активная базовая валюта, валютные счета, форма `Purchase/Sale/Conversion/Denomination` с проверкой деноминации `1.x → 1.x`), «Отчёты» (ленивое дерево по `path`), «OLAP» (уровень, период, каталог по `code`, плоская таблица `rowFields + columnFields + pageFields + dataField`), «Администрирование» (вкладки: пользователи, группы и членство, табличные пространства с предупреждением об удалении БД/ACL, ACL).
- После мутаций инвалидируются React Query-кэши `accounts`, `transactions`, `report`, `balances`, `olapCatalog`, `olapReport`; после смены языка — все запросы.

### 7. Мультиязычность (ru/en)

- `i18next` + `react-i18next`, ресурсы `src/i18n/locales/ru.json` и `en.json` (ru — фолбэк, `load: 'languageOnly'`, `initAsync: false`), типизация ключей через module augmentation (`i18next.d.ts`); ключи enum-подписей — в `labels.ts` (`enums.*`).
- `localStorage['hb.lang']` = `system` (по умолчанию) | `ru` | `en`; `system` определяется по `navigator.languages`/`navigator.language` (первый `ru*`/`en*`, иначе `ru`) и слушает `window.languagechange`; в запросы уходит короткий тег `Accept-Language: ru|en`.
- Переключение мгновенное (SPA): `i18n.changeLanguage`, `ConfigProvider locale` (`ruRU`/`enUS`), `dayjs.locale`, `document.documentElement.lang`, `document.title`; переключатель — в шапке и на экранах входа/выбора ТП. Отличие от WinForms (там язык применяется после перезапуска, ADR-0036) сознательное.
- Смена языка инвалидирует серверно-локализованные запросы (ключи `/api/report`, `/api/olap*` включают язык); `path`/`code` при этом не меняются.
- Переводятся все строки UI, enum-подписи, клиентская валидация и клиентские fallback-ошибки; данные пользователя, комментарии, имена ТП/пользователей и демо-данные не переводятся. Бренд: ru — «Домашняя бухгалтерия HB», en — `HomeBuh`; глоссарий — из `localization-plan.md`.
- Форматы чисел/дат следуют региональным настройкам браузера, а не языку UI (наследовано из ADR-0036); календарь/placeholder'ы antd — по языку UI.

### 8. Тесты и проверка

- `src/HB.Web` (`npm run lint`, `npm run typecheck`, `npm run test`, `npm run build`): 25 тестов Vitest (паритет ключей/подстановок ru/en и бренд, резолвер языка, мгновенное переключение и `hb.lang`, `http.ts` — заголовки, single-flight refresh, повтор, отсутствие разлогина на доменный 401, локализованные fallback-ошибки, `tokenStore`/JWT, `nextArticleCode`, форматирование независимо от языка UI); production-сборка с ленивыми страницами и ручным разделением вендоров (`antd-vendor`, `react-vendor`, `data-vendor`).
- `HB.Server.Tests` — 37 тестов (29 прежних + 8 `CorsTests`); полный прогон `HB.Migration.sln` — 194/194 (Localization 51, Client.Tree 73, Infrastructure.Data 5, Bootstrap 28, Server 37); `dotnet build HB.Migration.sln` — 0 ошибок (только прежние NU1902/NU1903 по транзитивному `System.Security.Cryptography.Pkcs`).
- Docker-смоук: `docker build -t hb-web:3.0 src/HB.Web`; контейнер с `HB_API_BASE_URL=http://localhost:60438` и `HB.Server` с `Cors__AllowedOrigins__0=http://localhost:18080`: `/healthz` → 200, `/config.js` содержит URL, CSP `connect-src` включает origin API, `/` и deep-link `/reports` отдают SPA, `/assets/*` — `immutable`.
- Ручной Playwright-прогон против реального `HB.Server` (LocalDB-сиды `--selftest`) и контейнера: вход `admin/admin123` → автоматический выбор ТП `primary` → `/expenses` (дерево отчёта и список расходов), добавление расхода «Хлеб» 10.50 BYN с автоматическим созданием статьи и обновлением суммы дерева (365,50 → 376,00), мгновенное переключение ru → en (подписи, antd locale, `document.title = HomeBuh`), «OLAP» в en (`catalog=true`, затем `code=expenses`; локализованные поля «Year/Quarter/Month/…»), «Администрирование» (вкладки, пользователь `admin`), тёмная тема.

## Последствия и ограничения

- Отдельный origin требует настройки `Cors:AllowedOrigins` на `HB.Server` и HTTPS для обоих хостов; `HB_API_BASE_URL` — браузерный адрес, а не внутренний адрес контейнера.
- Образ фронтенда собирается с `npm ci` и `run-vite.mjs`; при путях с `#` на Windows используется `subst` (временный диск), на обычных путях и в Linux-контейнере — прямой запуск. CI должен выполнять `npm ci && npm run lint && npm run typecheck && npm run test && npm run build` и `docker build` отдельно от `dotnet`-решения.
- Access-токен не переживает перезагрузку вкладки — восстанавливается через refresh; refresh в `sessionStorage` не разделяется между вкладками (новая вкладка требует повторного входа), режима «Запомнить меня» нет. Серверного logout и отзыва отдельных refresh-токенов нет (ADR-0034).
- В форме расхода создаётся только новая статья в выбранной группе; создание групп/валют — в разделе «Счета»; доходы выбирают существующие статьи. Нет UI провайдеров курсов валют и создания новой базовой валюты `1.N`, экспорта в Excel, серверного пейджинга проводок (GET возвращает всё, фильтры клиентские) и push-обновлений.
- Серверные особенности не менялись: часть эндпоинтов транзакций/создания счетов отдаёт `401` на доменные ошибки (клиент отличает их от истёкшей сессии по результату refresh), часть админ-эндпоинтов может вернуть `500` без `{ error }` (показывается локализованный `HTTP 500`). Унификация кодов — отдельная задача.
- Числовые enum и camelCase-контракт синхронизируются с C# вручную (`types.ts`, `labels.ts`); генерация из OpenAPI — возможное развитие.
- Бандл `antd-vendor` ≈ 1,2 МБ (≈392 КБ gzip); страницы разбиты на отдельные чанки.
