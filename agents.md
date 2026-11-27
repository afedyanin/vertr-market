# AGENTS.md

Инструкции для AI-агентов и разработчиков, работающих с репозиторием `vertr-market`.
Перед изменениями прочитайте этот файл, [README.md](README.md) и README затрагиваемого проекта.

## 1. О проекте

`vertr-market` — исследовательская система алгоритмической торговли парными
стратегиями (статистический арбитраж) на фильтре Калмана. По умолчанию
используется sandbox T-Invest. Проект не является инвестиционной рекомендацией
и не предназначен для боевой торговли без дополнительного аудита рисков.

Стек: .NET 10, ASP.NET Core, NUnit, Serilog, OpenTelemetry/Prometheus,
StackExchange.Redis, MessagePack, System.Text.Json, Tinkoff InvestApi, Docker
Compose.

### Поток данных

```text
T-Invest API
  └─ Market.Gateways.Tinvest
       ├─ books:{assetId}   (OrderBookDepth, JSON) ─┬─ Market.Host
       │                                            └─ Market.FileWriter
       ├─ trades:{assetId}  (MyTrade, JSON) ───────── Market.Host
       └─ signals:{assetX}:{assetY} (PairTradingSignal, JSON) ← Market.Host
            └─ исполнение ордеров, отчёты в orders:*
```

- Обмен между процессами — Redis pub/sub с JSON-сериализацией. Доставка не
  гарантируется: это не очередь.
- `Market.FileWriter` складывает стаканы в gzip-файлы (`books_YYYY-MM-DD.bin.gz`)
  батчами `List<OrderBookDepth>` по 1000 записей или раз в 5 секунд через
  MessagePack.
- `Market.BacktestEngine` офлайн читает те же файлы и прогоняет стратегию через
  эмулятор исполнения.

### Карта репозитория

| Путь | Назначение |
|---|---|
| `src/Market.Core` | Доменная модель, стратегии, фильтры Калмана, `AlgoFactory`, чтение файлов стаканов |
| `src/Market.Infrastructure` | Redis publishers/subscribers, `BacktestOrderExecution`, сверка позиций, execution-хелперы |
| `src/Market.Gateways.Tinvest` | Web API и фоновые сервисы T-Invest: стримы, исполнение ордеров |
| `src/Market.Host` | Web API стратегий/портфелей, runtime стратегий |
| `src/Market.FileWriter` | Запись потока стаканов из Redis в файлы |
| `src/Market.BacktestEngine` | Консольный бэктестер, JSON-результат `Portfolio` |
| `src/Market.ApiClient` | DTO-контракты Host API |
| `tests/*` | NUnit-тесты; тестовые данные — в `Books/` и `Data/` |
| `docs/` | Исследовательские материалы (на русском) |
| `infra/compose.yaml` | Redis, RedisInsight, Grafana, Prometheus |
| `compose.yaml` | `host`, `tinvest`, `filewriter` |

## 2. Обязательные правила

### 2.1. Язык кода — только английский

> All comments and string literals in C# source files must be written in English.

**Жёсткое требование:** все комментарии и строковые литералы в `.cs`-файлах
должны быть на английском языке. Это относится к:

- XML-документации (`<summary>`, `<param>`, `<remarks>`, ...);
- комментариям `//` и `/* ... */`;
- сообщениям исключений;
- сообщениям логирования;
- текстам `Console.WriteLine`/CLI-справки;
- сообщениям assert'ов и прочим human-readable строкам в тестах;
- именам типов, методов, переменных и констант.

В `.cs`-файлах не должно оставаться кириллицы. Технические идентификаторы
протокола (JSON-ключи, имена Redis-каналов, env-переменные, параметры CLI)
не переводятся и сохраняют текущее написание.

Проверка перед завершением задачи:

```powershell
Get-ChildItem -Recurse -Filter *.cs |
  Where-Object { $_.FullName -notmatch '\\(bin|obj)\\' } |
  Select-String '[А-Яа-яЁё]'
```

Команда должна ничего не выводить.

Документация (`README.md`, `docs/`, README проектов) ведётся на русском языке,
если явно не попросили иначе.

### 2.2. Правила кодирования

Правила задаются NuGet-пакетом **Workleap.DotNet.CodingStandards** и локальными
оверрайдами. Это gating-настройки: при сборке включены анализаторы, а
предупреждения считаются ошибками.

| Источник | Что задаёт |
|---|---|
| [Directory.Build.props](Directory.Build.props) | `net10.0`, `Nullable`, `ImplicitUsings`, `TreatWarningsAsErrors=true`, подключение `Workleap.DotNet.CodingStandards` 2.0.9 (`PrivateAssets=all`) |
| [.editorconfig](.editorconfig) | Локальные оверрайды: отключённые диагностики `IDE*`, `CA*`, `MA*` |
| [Workleap.DotNet.CodingStandards (GitHub)](https://github.com/workleap/wl-dotnet-codingstandards) | Полный набор правил пакета |
| [Workleap.DotNet.CodingStandards (NuGet)](https://www.nuget.org/packages/Workleap.DotNet.CodingStandards) | Версии и история пакета |

Пакет включает стиль, качество, безопасность и производительность:
`AnalysisLevel=latest-all`, `EnforceCodeStyleInBuild=true`,
`GenerateDocumentationFile=true`, детерминированную сборку, аудит NuGet и
запрет отдельных API. В частности, запрещены:

- `DateTime.Now`, `DateTimeOffset.Now` — используйте `DateTime.UtcNow`,
  `DateTimeOffset.UtcNow`;
- `DateTimeOffset.DateTime` — используйте `DateTimeOffset.UtcDateTime`;
- `StringComparison.InvariantCulture*` и `StringComparer.InvariantCulture*` —
  используйте `Ordinal`/`OrdinalIgnoreCase`;
- `Newtonsoft.Json` (если включён `BanNewtonsoftJsonSymbols`). В проекте
  используется `System.Text.Json`.

Требования к работе с правилами:

1. Не отключайте и не ослабляйте диагностику без обоснования и согласования.
2. Отключение допускается только через `.editorconfig` строкой
   `dotnet_diagnostic.<ID>.severity = none` с комментарием-причиной.
3. Не добавляйте альтернативные наборы анализаторов (StyleCop и т.п.) без
   отдельного обсуждения.
4. Для автоисправления стиля используйте `dotnet format`, а не ручную
   переформатировку всего файла.
5. `TreatWarningsAsErrors=true`: сборка с предупреждениями считается неуспешной.
   Не подавляйте предупреждения «по месту» без необходимости.

Примечание: `tests/Market.Core.Tests/Market.Core.Tests.csproj` локально
переопределяет версию пакета на 2.0.7. Не тиражируйте такие оверрайды без
причины; базовой версией считается версия из `Directory.Build.props`.

### 2.3. Стиль кода в этом репозитории

- File-scoped namespaces, 4 пробела, `_camelCase` для private-полей.
- Включены nullable reference types; избегайте `!` без доказанного инварианта.
- Неизменяемые DTO — `record`/`record class`; изменяемая доменная модель —
  классы (`Position`, `Portfolio`).
- Настройки — отдельные классы + `IOptions<T>`/`BindConfiguration`, с
  `Validate`/`ValidateOnStart`, если значение критично.
- Время — только UTC. Форматирование/сравнение строк — `Ordinal*`.
- Логирование — структурированное, через `ILogger`/Serilog-шаблоны.
- Комментарии объясняют «почему», а не «что». Не оставляйте закомментированный
  код и мёртвые ветки.
- Публичные типы и методы в `Market.Core` документируются XML-комментариями на
  английском.

## 3. Архитектурные правила

### 3.1. Направление зависимостей

```text
Market.Core  ←  Market.Infrastructure  ←  Market.Host / TInvest / FileWriter / BacktestEngine
```

- `Market.Core` не должен зависеть от инфраструктуры, ASP.NET Core, Redis или
  T-Invest SDK.
- Redis, T-Invest, файловый ввод-вывод и эмуляция исполнения живут в
  `Market.Infrastructure` или в приложениях.
- Общие контракты и модели — в `Market.Core.Models`.

### 3.2. Новая стратегия

1. Реализуйте `IPairTradingAlgo` (`ProcessBook`), при необходимости —
   `IPositionReconcilable`.
2. Валидируйте параметры в конструкторе; для некорректных значений бросайте
   `ArgumentException`/`ArgumentOutOfRangeException` с английским сообщением.
3. Добавьте ключи параметров в `AlgoMetadata.Keys` и регистрацию в
   `AlgoFactory.Create`.
4. Добавьте пример метаданных в `src/Market.BacktestEngine/examples/`.
5. Покройте логику тестами в `tests/Market.Core.Tests`; при необходимости —
   бэктест-тестом.
6. Обновите `README.md` и `src/Market.BacktestEngine/README.md`, если изменились
   параметры или поведение.

Текущие стратегии: `KalmanMidPriceAlgo`, `KalmanHalfLifeMidPriceAlgo`,
`DynamicKalmanMidPriceAlgo`, `DynamicKalmanVwapAlgo`, `KalmanFilterBasicStrategy`,
`RandomPairTradingStrategy`, `DummyRandomAlgo`.

### 3.3. Redis и сериализация

Каналы: `books:{assetId}`, `trades:{assetId}`, `signals:{assetX}:{assetY}`,
`orders:requests:{assetId}`, `orders:responses:{assetId}`,
`orders:errors:{assetId}`, `orders:trades:{assetId}`.

- Не меняйте имена каналов и JSON-ключи без миграции всех потребителей.
- Публикация идёт с `FireAndForget`; не полагайтесь на гарантированную доставку.
- Публикатор отправляет объект через его runtime-тип (`JsonSerializer.Serialize(obj, obj.GetType())`).
- **Важно:** `System.Text.Json` не использует параметризованный конструктор
  `readonly struct` автоматически. Для таких типов (например,
  `OrderBookLevel`) обязателен `[JsonConstructor]`, иначе уровни стакана
  десериализуются как `Price=0, Size=0`. На это есть регрессионные тесты в
  `tests/Market.Core.Tests/Models/OrderBookDepthJsonTests.cs`.

### 3.4. Конфигурация и секреты

- Источники: `appsettings.json` → `appsettings.{Environment}.json` → переменные
  окружения → аргументы командной строки.
- В Docker используется `ASPNETCORE_ENVIRONMENT=Docker` / `DOTNET_ENVIRONMENT=Docker`.
- Секреты (токен T-Invest, `AccountId`) передаются только через `.env` или env.
  `.env` не коммитится; в репозитории допустимы только плейсхолдеры и
  `*.example.json`.
- Новые настройки добавляйте в `appsettings.json` с безопасным значением по
  умолчанию и документируйте в `README.md`.

### 3.5. Исполнение ордеров

- Движок исполнения идемпотентен, использует TTL, таймауты и сериализацию
  сигналов по стратегии. Не ломайте эти инварианты.
- Если вторая нога пары в неизвестном состоянии, автоматическое закрытие не
  выполняется — требуется ручное вмешательство. Не добавляйте «слепой» хедж.
- Комиссия приходит на весь ордер, а сделки — по одной; распределение комиссии
  должно сохранять её сумму.

## 4. Сборка, тесты и данные

```bash
dotnet build Market.slnx
dotnet test Market.slnx

# отдельный проект
dotnet test tests/Market.Core.Tests/Market.Core.Tests.csproj

# бэктест
dotnet run --project src/Market.BacktestEngine -- \
  --data <books_YYYY-MM-DD.bin.gz> \
  --metadata src/Market.BacktestEngine/examples/kalman-filter-basic.json
```

- Тестовый фреймворк — NUnit. Тесты именуются по схеме
  `Method_Scenario_ExpectedResult`.
- Тестовые записи стаканов лежат в `tests/**/Books` и `tests/**/Data` и
  копируются в output через `.csproj`. Не перезаписывайте и не удаляйте их без
  явной просьбы.
- Каталог `books/` в корне — runtime-данные `Market.FileWriter`, он в
  `.gitignore`. Не коммитьте и не редактируйте записи.
- Часть тестов зависит от локальных данных. Перед выводами о регрессии
  проверьте baseline: возможно, тест падал и до ваших изменений (например,
  отсутствует файл данных или запись содержит нулевые уровни).
- `bin/`, `obj/`, `logs/` не редактируются вручную.

### Definition of done

- [ ] `dotnet build Market.slnx` — 0 warnings / 0 errors.
- [ ] `dotnet test Market.slnx` — без новых падений; существующие падения
      объяснены.
- [ ] В изменённых `.cs` нет кириллицы (см. проверку в п. 2.1).
- [ ] Новое поведение и настройки отражены в документации.
- [ ] Нет секретов, `.env`, записей стаканов и артефактов сборки в диффе.
- [ ] Дифф минимален: нет посторонней переформатировки и переименований.

## 5. Docker

```bash
# 1. Инфраструктура (создаёт внешнюю сеть infra_infra)
docker compose -f infra/compose.yaml up -d

# 2. Приложение
docker compose -f compose.yaml up --build
```

- `Market.FileWriter` пишет в bind-mount `${BOOKS_HOST_DIR:-./books}`;
  внутри контейнера — `/data/books` (`FileWriterSettings__OutputDirectory`).
- В контейнере логи идут только в stdout; файловый sink отключён.
- Для Linux каталог хоста должен быть доступен на запись `APP_UID` (1654).

## 6. Рабочий процесс агента

1. Прочитайте `AGENTS.md`, `README.md`, `Directory.Build.props`,
   `.editorconfig` и README конкретного проекта.
2. Проверьте `git status`: в рабочем дереве могут быть незакоммиченные изменения
   пользователя. Не перезаписывайте и не откатывайте их.
3. Сначала исследуйте код и воспроизведите поведение, затем меняйте.
4. Делайте минимальные изменения в существующем стиле; не переформатируйте
   файлы целиком.
5. Не трогайте `bin/`, `obj/`, `logs/`, `books/`, `.env`, секреты и чужие
   файлы данных.
6. Запускайте сборку и релевантные тесты. В отчёте указывайте точные команды и
   результаты.
7. Не выполняйте `git commit`, `push`, `reset --hard` и удаление данных без
   явного указания пользователя.
8. Если задача затрагивает публичный контракт (HTTP API, Redis-каналы, формат
   файлов, параметры CLI), обновите README и явно перечислите изменения.

## 7. Полезные ссылки

- [README.md](README.md) — архитектура, запуск, API, конфигурация, ограничения.
- [src/Market.BacktestEngine/README.md](src/Market.BacktestEngine/README.md) —
  параметры бэктестера и примеры запуска.
- [docs/qty2lots.md](docs/qty2lots.md) — исследование по пересчёту qty в лоты
  (исторический материал, не источник истины для кода).
- [Directory.Build.props](Directory.Build.props) — версия .NET и настройки
  сборки/анализаторов.
- [.editorconfig](.editorconfig) — локальные оверрайды правил кодирования.
- [Workleap.DotNet.CodingStandards](https://github.com/workleap/wl-dotnet-codingstandards) —
  документация набора правил.
