# vertr-market — парный трейдинг на фильтре Калмана

Система алгоритмической торговли типовыми стратегиями парного трейдинга
(статистический арбитраж) на основе фильтра Калмана.

> **Статус:** исследовательский проект и sandbox-торговля. Система не является
> инвестиционной рекомендацией и не рассчитана на боевую торговлю без
> дополнительной проверки, ограничения рисков и аудита.

## Содержание

- [Архитектура](#архитектура)
- [Быстрый старт](#быстрый-старт)
- [Проекты solution](#проекты-solution)
- [HTTP API](#http-api)
- [Конфигурация](#конфигурация)
- [Потоки данных в Redis](#потоки-данных-в-redis)
- [Формат файлов order books](#формат-файлов-order-books)
- [Наблюдаемость](#наблюдаемость)
- [Тесты и бэктесты](#тесты-и-бэктесты)
- [Ограничения и известные проблемы](#ограничения-и-известные-проблемы)
- [Разработка](#разработка)

## Архитектура

Основные компоненты:

1. **Market.Gateways.Tinvest** подписывается на стримы стаканов и сделок
   T-Invest, публикует стаканы в Redis, принимает сигналы стратегий,
   конвертирует их в ордера через `RiskEngine` (хедж-коэффициент, фильтр по
   комиссиям, лимиты лотов), исполняет ордера через T-Invest API и публикует
   исполнения (`MyTrade`) и комиссии (`CommissionEntry`) обратно в Redis.
2. **Market.Host** получает стаканы из Redis, прогоняет их через активные
   стратегии, публикует сигналы и обновляет портфели по сделкам и комиссиям,
   поступающим от гейтвея.
3. **Market.FileWriter** записывает поток стаканов в сжатые файлы для
   последующего анализа и воспроизведения.

Бэктесты (`tests/Market.Backtest.Tests`) работают офлайн: те же файлы
стаканов прогоняются через стратегию и `RiskEngine` с эмулятором исполнения
`BacktestOrderExecution`.

## Быстрый старт

### Требования

- .NET SDK **10.0.4xx** (`dotnet --version`);
- Docker Desktop / Docker Engine с Compose v2;
- токен и sandbox-аккаунт T-Invest API.

### 1. Запуск инфраструктуры

```bash
docker compose -f infra/compose.yaml up -d
```

Будут запущены:

| Сервис | Адрес |
|---|---|
| Redis | `localhost:6379` |
| RedisInsight | http://localhost:5540 |
| Grafana | http://localhost:3000 |
| Prometheus | http://localhost:9090 |

Compose-проект называется `infra`, поэтому создаётся внешняя сеть
`infra_infra`. Именно её ожидает корневой `compose.yaml`.

### 2. Настройка секретов

Скопируйте пример и заполните значения:

```bash
cp .env.example .env
```

```powershell
# Windows PowerShell
Copy-Item .env.example .env
```

```dotenv
TINVEST_TOKEN=<токен sandbox-доступа>
TINVEST_ACCOUNT_ID=<идентификатор sandbox-аккаунта>
BOOKS_HOST_DIR=./books
```

`.env` не должен попадать в git. Не коммитьте `appsettings.*.json` с реальными
токенами: в репозитории допустимы только плейсхолдеры и example-файлы.

### 3. Запуск приложения

```bash
docker compose -f compose.yaml up --build
```

| Сервис | Docker | Локально |
|---|---|---|
| Market.Host | http://localhost:7001 | http://localhost:5001 |
| Market.Gateways.Tinvest | http://localhost:7002 | http://localhost:5002 |
| Market.FileWriter | без порта, пишет в `${BOOKS_HOST_DIR:-./books}` | `books/` в рабочем каталоге |
| Swagger UI | `/swagger` | `/swagger` |
| Prometheus-метрики | `/metrics` | `/metrics` |

`Market.FileWriter` стартует вместе с остальными сервисами и пишет книги в
bind-mount каталог на хосте. По умолчанию это `./books` рядом с
`compose.yaml`; путь можно переопределить переменной `BOOKS_HOST_DIR` в
`.env`. Внутри контейнера каталог задаётся
`FileWriterSettings__OutputDirectory=/data/books`.

На Linux каталог хоста должен быть доступен на запись пользователю
контейнера (`APP_UID`, по умолчанию `1654`).

`Market.FileWriter` всегда пишет логи в stdout (их собирает Docker). Локальный
запуск дополнительно дублирует их в `logs/host-.log`; в контейнере файловый
sink отключён. Sink-и настраиваются в коде, потому что Serilog не умеет
накладывать массивы `WriteTo` из нескольких `appsettings*.json`.

Проверка:

```bash
curl http://localhost:7001/algos
curl http://localhost:7001/portfolios
```

### Локальный запуск без Docker

Инфраструктура (Redis) должна быть запущена. Токен передайте переменной
окружения, чтобы не хранить его в файле. Если рядом есть локальный
`appsettings.Development.json`, он имеет приоритет над `appsettings.json`:

```bash
# bash
export TinvestSettings__InvestApiSettings__AccessToken=<token>
export TinvestSettings__AccountId=<account-id>

dotnet run --project src/Market.Gateways.Tinvest
dotnet run --project src/Market.Host
dotnet run --project src/Market.FileWriter
```

```powershell
# PowerShell
$env:TinvestSettings__InvestApiSettings__AccessToken = "<token>"
$env:TinvestSettings__AccountId = "<account-id>"

dotnet run --project src/Market.Gateways.Tinvest
dotnet run --project src/Market.Host
dotnet run --project src/Market.FileWriter
```

Порты локального запуска заданы в `Properties/launchSettings.json`
(`5001` и `5002`). Для запуска с профилем `Docker` вне compose можно
использовать `appsettings.Docker.example.json` как основу для локального
`appsettings.Docker.json`.

## Проекты solution

| Проект | Назначение |
|---|---|
| `src/Market.Core` | Доменная модель, стратегии, фильтры Калмана, `RiskEngine`, `HedgeCalculator`, `AlgoFactory`, обработка ордеров и сделок |
| `src/Market.Gateways.Tinvest` | Web API и фоновые сервисы T-Invest: стримы стаканов/сделок, `RiskEngineService`, исполнение ордеров, REST-прокси |
| `src/Market.Host` | Web API управления стратегиями и портфелями, runtime стратегий, обновление портфелей по сделкам и комиссиям |
| `src/Market.Infrastructure` | Redis publishers/subscribers, `FileStore` (чтение стаканов и метаданных стратегий), репозитории, `PairTradingStrategyWrapper` |
| `src/Market.ApiClient` | DTO-контракты ответов Host API и запросов гейтвея. HTTP-клиент (Refit) пока не реализован |
| `src/Market.FileWriter` | Утилита записи потока стаканов из Redis в `books_YYYY-MM-DD.bin.gz` (каталог настраивается) |
| `tests/Market.Core.Tests` | NUnit-тесты ядра (фильтр, хедж-калькулятор, модели, чтение файлов стаканов) |
| `tests/Market.Infrastructure.Tests` | NUnit-тесты инфраструктуры (статические данные, загрузчик метаданных) |
| `tests/Market.Backtest.Tests` | Бэктесты: harness (`BacktestRun`, `BacktestOrderExecution`) и NUnit-тесты по записанным стаканам |
| `tests/Market.FileWriter.Tests` | NUnit-тесты записи стаканов в файлы |
| `tests/Market.Gateways.Tinvest.Tests` | NUnit-тесты диспетчеризации ордеров: `StrategyRequestQueue` (порядок внутри стратегии, параллелизм между стратегиями) |

## HTTP API

### Market.Host

| Метод | Путь | Описание |
|---|---|---|
| `GET` | `/algos` | Список стратегий |
| `POST` | `/algos` | Создание стратегии. Повторный `strategyId` возвращает `400` |
| `DELETE` | `/algos/{strategyId:guid}` | Удаление стратегии |
| `GET` | `/portfolios` | Все портфели |
| `GET` | `/portfolios/{strategyId:guid}` | Портфель стратегии |
| `GET` | `/swagger` | Swagger UI |
| `GET` | `/openapi/v1.json` | OpenAPI-документ |
| `GET` | `/metrics` | Prometheus-метрики |

Обновления стратегии (`PUT/PATCH`) и отдельного endpoint’а статуса сейчас нет.
Стратегии и портфели хранятся в памяти процесса и теряются при рестарте.

Пример создания стратегии:

```bash
curl -X POST http://localhost:7001/algos \
  -H "Content-Type: application/json" \
  -d '{
    "strategyId": "3fa85f64-5717-4562-b3fc-2c963f66afa8",
    "assetX": 10,
    "assetY": 12,
    "algoType": "KalmanFilterBasicStrategy",
    "algoParams": {
      "Delta": 1e-6,
      "ObsNoise": 1.5,
      "EntryThreshold": 5.0,
      "ExitThreshold": 0.001,
      "WarmupTicks": 50,
      "PriceRatio": 1.0,
      "WorkingTimeCron": "* 9-17 * * 1-5"
    }
  }'
```

`assetX`/`assetY` — числовые идентификаторы инструментов (`ushort id` из
справочников `JsonStaticData`). Ключи `algoParams` определены в
`AlgoMetadata.Keys`; единственный зарегистрированный в `AlgoFactory` тип
стратегии — `KalmanFilterBasicStrategy`. Опциональный ключ `WorkingTimeCron`
задаёт cron-выражение в UTC (Cronos: 5 полей или 6 полей с секундами);
`PairTradingAlgoBase.ProcessBook` обрабатывает книги, время которых попадает в
минуты, выбранные выражением (секунды стакана игнорируются).

### Market.Gateways.Tinvest

| Метод | Путь | Описание |
|---|---|---|
| `GET` | `/api/accounts` | Счета T-Invest |
| `GET` | `/api/accounts/sandbox` | Sandbox-счета |
| `POST` | `/api/accounts/sandbox?accountName=...` | Открыть sandbox-счёт |
| `DELETE` | `/api/accounts/sandbox/{accountId}` | Закрыть sandbox-счёт |
| `PUT` | `/api/accounts/sandbox/{accountId}` | Пополнение sandbox-счёта (`Money`) |
| `GET` | `/api/accounts/positions/{accountId}?isSandbox=true` | Позиции |
| `GET` | `/api/assets/find?query=...` | Поиск инструмента |
| `GET` | `/api/assets/by-ticker/{classCode}/{ticker}?rawData=false` | Инструмент по тикеру |
| `GET` | `/api/assets/share-by-id/{shareId:guid}?rawData=false` | Акция по UID |
| `GET` | `/api/assets/future-by-id/{futureId:guid}?rawData=false` | Фьючерс по UID |
| `POST` | `/api/orders` | Ручная отправка ордера |
| `GET` | `/api/subscriptions` | Текущие подписки на стаканы |
| `GET` | `/swagger` | Swagger UI |
| `GET` | `/metrics` | Prometheus-метрики |

В `POST /api/orders` знак `qtyLots` задаёт направление (`> 0` — покупка,
`< 0` — продажа), `price = 0` означает рыночный ордер.

## Конфигурация

Настройки читаются из `appsettings.json`, `appsettings.{Environment}.json`,
переменных окружения и аргументов командной строки. В Docker используется
`ASPNETCORE_ENVIRONMENT=Docker`.

| Ключ | Переменная окружения | По умолчанию | Примечание |
|---|---|---|---|
| `ConnectionStrings:Redis` | `ConnectionStrings__Redis` | `localhost:6379` | В Docker — `redis:6379` |
| `StaticDataDirectory` | `StaticDataDirectory` | `JsonStaticData` | Каталог JSON-справочников `Market.Host` |
| `TinvestSettings:InvestApiSettings:AppName` | `TinvestSettings__InvestApiSettings__AppName` | `VERTR` | Имя приложения для T-Invest API |
| `TinvestSettings:InvestApiSettings:AccessToken` | `TinvestSettings__InvestApiSettings__AccessToken` | `<API_TOKEN>` | Секрет, только через env/secret store |
| `TinvestSettings:InvestApiSettings:Sandbox` | `TinvestSettings__InvestApiSettings__Sandbox` | `true` | Sandbox-режим |
| `TinvestSettings:AccountId` | `TinvestSettings__AccountId` | sandbox-id | Счёт для ордеров |
| `TinvestSettings:Subscriptions` | `TinvestSettings__Subscriptions__0`, `__1`, … | список тикеров MOEX | Формат `CLASSCODE:TICKER` (акции + фьючерсы) |
| `TinvestSettings:OrderBookDepth` | `TinvestSettings__OrderBookDepth` | `10` | Допустимо 1, 10, 20, 30, 40, 50 |
| `TinvestSettings:DataStreamEnabled` | `TinvestSettings__DataStreamEnabled` | `false` | Стрим стаканов; в Docker-профиле — `true` |
| `TinvestSettings:TradesStreamEnabled` | `TinvestSettings__TradesStreamEnabled` | `false` | Стрим сделок по ордерам; в Docker-профиле — `true` |
| `TinvestSettings:StaticDataDirectory` | `TinvestSettings__StaticDataDirectory` | `JsonStaticData` | Каталог JSON-справочников |
| `TinvestSettings:OrderRequestTimeout` | `TinvestSettings__OrderRequestTimeout` | `10s` | Таймаут запроса ордера; исход — `Unknown` |
| `TinvestSettings:SignalMaxAge` | `TinvestSettings__SignalMaxAge` | `5s` | Устаревшие сигналы отбрасываются |
| `TinvestSettings:FeeRate` | `TinvestSettings__FeeRate` | `0` | Ставка комиссии (доля оборота); используется `RiskEngine` для фильтрации сигналов |
| `FileWriterSettings:OutputDirectory` | `FileWriterSettings__OutputDirectory` | `books` | Каталог для `books_YYYY-MM-DD.bin.gz`; в Docker — `/data/books` |
| `TinvestSettings:OutputDirectory` | — | `tinvest` | Сейчас не используется |
| `TinvestSettings:TradeAggergationInterval` | — | `5s` | Сейчас не используется |

`JsonStaticData` (каталог гейтвея) содержит описания инструментов MOEX —
JSON-массивы `Asset`: акции (SBER, GAZP, LKOH, OZON, YNDX и др.) и фьючерсы
`SPBFUT` на них. У каждого инструмента есть локальный числовой `id`
(`ushort`), который используется как `assetId` в Redis-каналах, стратегиях и
портфелях. Пустые элементы в `Subscriptions` игнорируются. Docker-профиль
(`appsettings.Docker.json`) включает стримы (`DataStreamEnabled`,
`TradesStreamEnabled`), но не переопределяет список подписок.

## Потоки данных в Redis

Обмен между процессами идёт через Redis pub/sub. Сообщения сериализованы в JSON.

| Канал | Публикует | Читает | Payload |
|---|---|---|---|
| `books:{assetId}` | `Market.Gateways.Tinvest` | `Market.Host`, `Market.FileWriter` | `OrderBookDepth` |
| `signals:{assetX}:{assetY}` | `Market.Host` | `Market.Gateways.Tinvest` | `PairTradingSignal` |
| `trades:{assetId}` | `Market.Gateways.Tinvest` | `Market.Host` | `MyTrade` — исполнения с привязкой к стратегии и сигналу |
| `commissions:{assetId}` | `Market.Gateways.Tinvest` | `Market.Host` | `CommissionEntry` — комиссия по ордеру |
| `orders:requests:{assetId}` | `Market.Gateways.Tinvest` | внешние потребители | запрос ордера T-Invest |
| `orders:responses:{assetId}` | `Market.Gateways.Tinvest` | внешние потребители | ответ T-Invest |
| `orders:errors:{assetId}` | `Market.Gateways.Tinvest` | внешние потребители | `OrderErrorEvent` (ошибка/таймаут) |
| `orders:trades:{assetId}` | `Market.Gateways.Tinvest` | внешние потребители | `OrderTrades` — сырые данные стрима сделок |

Публикация выполняется с `CommandFlags.FireAndForget`, поэтому доставка не
гарантируется. Это pub/sub, а не очередь: при отсутствии подписчика сообщение
теряется.

Исход отправки ордера классифицируется как `Succeeded`, `DefinitelyFailed`
(отклонён биржей) или `Unknown` (таймаут, сетевой сбой — состояние ордера
неизвестно). При ошибках и неизвестном состоянии публикуется
`OrderErrorEvent` в `orders:errors:{assetId}`; автоматическое закрытие
(«слепой» хедж) второй ноги пары не выполняется — требуется участие
оператора. При фатальных сбоях `RiskEngineService` и движка исполнения
сервис пишет `Critical` и останавливает процесс, чтобы ордера не остались
без контроля.

Заявки одной стратегии исполняются строго последовательно (в порядке
поступления), заявки разных стратегий — параллельно. Это сохраняет корреляцию
ног пары и не блокирует независимые стратегии.

## Формат файлов order books

`Market.FileWriter` пишет файлы `books/books_YYYY-MM-DD.bin.gz` (каталог
задаётся `FileWriterSettings:OutputDirectory`):

- gzip-сжатый поток;
- батчи `List<OrderBookDepth>` по 1000 записей или раз в 5 секунд;
- сериализация MessagePack;
- файл открывается в режиме `Append` и ротируется по дням;
- чтение — `Market.Infrastructure.FileStore.OrderBookFileReader.ReadAsync`.

Файлы примера лежат в `tests/Market.Core.Tests/Books` и
`tests/Market.Backtest.Tests/Data/Books`.

Бэктест выполняется harness'ом `tests/Market.Backtest.Tests/Harness`:
`BacktestRun` читает стаканы, метаданные стратегии
(`AlgoMetadataLoader`) и справочники инструментов
(`JsonStaticDataProvider`), прогоняет их через стратегию и `RiskEngine`, а в
конце принудительно закрывает оставшиеся позиции финальным сигналом
`Close`. Исполнение делает эмулятор `BacktestOrderExecution`: он принимает
`PairTradingSignal` и `PostOrderRequest` и исполняет заявку по уровням
стакана (покупка — по ask, продажа — по bid).
`BacktestExecutionOptions` задаёт проскальзывание (`SlippagePercent`,
меняет цену исполнения), комиссию (`CommissionPercent`), максимальный объём
одного трейда (`MaxTradeQty`, `0` — не дробить) и долю доступной ликвидности
уровня (`MaxLevelParticipation`). Расписание задаётся cron-выражением в
параметре стратегии `WorkingTimeCron` (UTC) и проверяется в
`PairTradingAlgoBase.ProcessBook`; книги вне выбранных минут игнорируются.
Объёмы в заявках задаются в лотах, а
`MyTrade.Qty` — в штуках (лоты умножаются на `LotSize` инструмента).
Комиссия возвращается отдельной записью `CommissionEntry` и накапливается в
`Portfolio`. Если ликвидности в стакане не хватает, заявка исполняется
частично. История позиций сохраняется снимками `PortfolioSnapshot`.

## Наблюдаемость

- Оба Web-хоста отдают Prometheus-метрики по `/metrics`.
- `infra/prometheus.yml` scrape-ит `vertr-market-tinvest-1:8080` и
  `vertr-market-host-1:8080`. Имена контейнеров стабильны благодаря
  `name: vertr-market` в корневом `compose.yaml`.
- Grafana доступна на `http://localhost:3000`; источник данных Prometheus
  (`http://prometheus:9090`) добавляется вручную.
- В `Market.Host` трейсинг настроен на OTLP gRPC `http://localhost:4317`, но
  collector/Jaeger в `infra/compose.yaml` закомментирован. В текущей
  конфигурации трейсы фактически никуда не отправляются.

## Тесты и бэктесты

```bash
# Все тесты
dotnet test Market.slnx

# Только тесты ядра
dotnet test tests/Market.Core.Tests/Market.Core.Tests.csproj

# Бэктест стратегии по записанным стаканам
dotnet test tests/Market.Backtest.Tests/Market.Backtest.Tests.csproj
```

`Market.Backtest.Tests` работает офлайн:
`BacktestRunTests.CanRunSimpleBacktest` читает файл стаканов
(`Data/Books`), метаданные стратегии (`Data/Strategies/basic_01.json`) и
справочники инструментов (`Data/StaticData`), а затем выводит в консоль
итоговый `Portfolio`, список сигналов и историю позиций.
`CollectMarketStatsTest` собирает базовую статистику (Min/Max/Median/StdDev)
по Beta, Spread и ZScore фильтра на записанных стаканах.

## Ограничения и известные проблемы

- **Состояние в памяти.** Стратегии и портфели хранятся в
  `ConcurrentDictionary` и теряются при перезапуске Host.
- **Один тип стратегии.** В `AlgoFactory` зарегистрирована только
  `KalmanFilterBasicStrategy`.
- **Нет обновления стратегий.** `POST /algos` только создаёт запись; повторный
  `strategyId` возвращает `400`. Endpoint’а статуса нет.
- **Нет аутентификации и авторизации** у Web API. Не выставляйте порты в
  публичную сеть.
- **Pub/sub без гарантий доставки.** Пропущенные сообщения не восстанавливаются.
- **Unbounded-каналы.** Медленный потребитель может привести к росту памяти.
- **Один общий Redis.** Каналы не namespaced по окружениям; несколько
  экземпляров системы будут мешать друг другу.
- **Неполный трейсинг.** OTLP-endpoint задан жёстко, collector не запущен.
- **Sandbox по умолчанию.** Проверяйте `Sandbox` и `AccountId` перед запуском
  на реальном счёте.
- **Секреты.** Реальные токены не должны храниться в `appsettings*.json`;
  используйте `.env`/переменные окружения и не добавляйте `.env` в git.

## Разработка

- Целевой framework — `net10.0`, задан в `Directory.Build.props`.
- Включены `Nullable`, `ImplicitUsings` и `TreatWarningsAsErrors`.
- Стиль и отключённые анализаторы — в `.editorconfig`. Не включайте
  отключённые правила без согласования с командой.
- Перед PR:

  ```bash
  dotnet build Market.slnx
  dotnet test Market.slnx
  ```

- Новый алгоритм добавляется реализацией `IPairTradingAlgo` и регистрацией в
  `AlgoFactory.Create`.
- Параметры стратегии описываются ключами `AlgoMetadata.Keys` и передаются в
  `algoParams` при создании. Значения могут быть JSON-числами или строками;
  расписание (`WorkingTimeCron`) задаётся cron-выражением, например `* 9-17 * * 1-5`.

