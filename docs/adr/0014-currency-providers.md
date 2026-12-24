# ADR-0014: Провайдеры курсов валют

- Статус: принято
- Дата: 2026-09-19

## Контекст

Legacy-провайдеры (`HB.CurrencyRatesProvider`) использовали **SOAP/ASMX** (`cbr.ru/DailyInfoWebServ/DailyInfo.asmx`, `nbrb.by/Services/ExRates.asmx`) и реестровую регистрацию плагинов (`HKLM\...\CurrencyRatesProviders` + `Assembly.LoadFrom`). Оба SOAP-сервиса устарели/отключены.

## Решения

### 1. Современные HTTP-источники

- **ЦБ РФ**: `https://www.cbr.ru/scripts/XML_daily.asp?date_req=dd/MM/yyyy` (XML, `windows-1251`; `XDocument.Load` декодирует по XML-декларации). Поля: `ID`/`NumCode`/`CharCode`/`Nominal`/`Name`/`Value`.
- **НБ РБ**: REST JSON `https://api.nbrb.by/exrates/currencies` и `https://api.nbrb.by/exrates/rates?periodicity=0&ondate=...`. Поля: `Cur_ID`/`Cur_Code`/`Cur_Abbreviation`/`Cur_Name`/`Cur_Scale`/`Cur_OfficialRate`.

### 2. Контракт и структура

- `HB.Contracts`: `ICurrencyRatesProvider` (`GetCurrenciesAsync`/`GetRatesAsync(date)`), `CurrencyEntity`, `CurrencyRate`, `ICurrencyProviderCatalog`.
- `HB.Infrastructure.Currency`: `CbrRatesProvider`, `NbrbRatesProvider`, `CurrencyProviderCatalog` (Component).
- Регистрация плагинов через реестр заменена на DI-каталог (Bootstrap привязывает `ICurrencyProviderCatalog`).
- Для HTTP-транспорта каталог и провайдеры отдаются сервером (`/api/currency/providers`, `/api/currency/providers/{name}/currencies|rates`, `/api/currency/settings`), клиент использует `RemoteCurrencyProviderCatalog`/`RemoteCurrencyRatesProvider`/`RemoteCurrencySettingsService`; в in-proc режиме провайдеры работают локально через `CurrencyProviderCatalog`. Иначе в установленной поставке с `transport=http` ветка «Валюты» показывала «Провайдеры курсов недоступны».

### 3. Дерево

Ветка «Валюты» → каталог → провайдеры → валюты с актуальными курсами (значение — курс, примечание — номинал + дата).

### 4. Удалено

Провайдер БВФБ (SOAP `StockAddRates`, биржевые курсы) — устаревший и нишевый; официальные курсы покрываются НБ РБ.

## Проверка

Актуальные данные на 19.09.2026: ЦБ РФ — 54 валюты (USD 84.1975, EUR 96.6671); НБ РБ — 30 валют (USD 3.0279, EUR 3.4736).
