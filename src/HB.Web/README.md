# HB.Web — веб-клиент HomeBuh

Тонкий клиент к HTTP-адаптеру `HB.Server` (React 19 + TypeScript + Vite + Ant Design, i18next ru/en).

## Разработка

```powershell
npm ci
npm run dev          # http://localhost:5173, /api проксируется на http://localhost:60438
```

Backend для локального запуска (см. `docs/adr/0034-jwt-revalidation-and-tablespace.md`):

```powershell
dotnet run --project ..\HB.Client.Tree --no-build -- --selftest   # сиды LocalDB: admin / admin123, ТП primary
$env:Jwt__Key = "<ключ >= 32 байт>"
dotnet run --project ..\HB.Server --urls http://localhost:60438
```

Прямой cross-origin в dev (без Vite-прокси): задать `VITE_API_BASE_URL=http://localhost:60438` и
добавить `http://localhost:5173` в `Cors:AllowedOrigins` (`appsettings.Development.json` уже содержит оба dev-origin).

> В Vite/Vitest путь проекта не должен содержать `#` (иначе ломается разбор URL). Скрипты `dev`, `build`,
> `preview`, `test` запускаются через `scripts/run-vite.mjs`: на Windows при наличии `#` в пути проект
> монтируется во временный диск через `subst` и Vite запускается уже с чистым путём.

## Проверки

```powershell
npm run lint
npm run typecheck
npm run test
npm run build
```

## Docker (отдельный хостинг)

```powershell
docker build -t hb-web:3.0 .
docker run --rm -p 8080:8080 -e HB_API_BASE_URL=http://localhost:60438 hb-web:3.0
```

`HB_API_BASE_URL` — адрес API с точки зрения браузера (попадает в `config.js` и CSP `connect-src`).
Пустое значение включает same-origin режим: при заданном `HB_API_UPSTREAM` nginx проксирует `/api/`
на указанный адрес API, поэтому Web UI работает с любого внешнего адреса/имени хоста без CORS:

```powershell
docker run --rm -p 8080:8080 -e HB_API_UPSTREAM=http://host.docker.internal:60438 hb-web:3.0
```

При прямом cross-origin (`HB_API_BASE_URL` задан) origin фронтенда должен быть разрешён на `HB.Server`
(`Cors:AllowedOrigins`, либо `Cors:AllowAnyOrigin=true` — токены передаются в заголовке `Authorization`,
cookies не используются).

## Язык интерфейса

`hb.lang` в `localStorage`: `system` (по браузеру, откат на `ru`) | `ru` | `en`. Переключение мгновенное,
во всех запросах передаётся `Accept-Language: ru|en`; серверные ошибки, подписи отчётов и OLAP приходят
на выбранном языке. Числа/даты форматируются по региональным настройкам браузера (см.
`docs/plans/localization-plan.md`).
