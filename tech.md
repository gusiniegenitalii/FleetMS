# tech.md: спецификация проекта Fleet

**Версия: v2** (2026-12-03)

**Основано на шаблоне: t1**

**Локализация: отложена**

Changelog:

- v2: архитектура изменена. Десктопное приложение WPF для механика и администратора. Водитель работает с уже готовой Google Формой, ответы попадают в Google Таблицу, приложение переносит их в PostgreSQL. Веб-сервис из v1 снят. Заморожены в слайсе 0A: схема данных (раздел 4), типы приложения, API данных (раздел 5), набор элементов управления (раздел 6). Продукт одноязычный (ru), перевод документов на русский отложен до слайса L.
- v1: веб-сервис на ASP.NET Core (снят, не используется).

---

## 0. Как читать этот файл

Это источник истины проекта. Читай его перед каждой задачей и выполняй как написано.

- Имена сущностей, полей, типов, функций и задач берутся отсюда. Свои варианты не придумывай.
- Нужного контракта здесь нет: СТОП, выдай блок `CONTRACT GAP` (раздел 13). Код с выдуманным типом не пиши.
- Файл меняет только владелец проекта. Каждое изменение контракта поднимает версию сверху файла. Пока `Локализация: отложена`, переводов документов нет, после слайса L владелец обновляет и их (раздел 17).
- Работаешь один слайс за заход. Стадии и слайсы описаны в разделе 15, иди по нему сверху вниз.
- Читай только `tech.md`. Переводы это зеркала для людей. При расхождении побеждает `tech.md`.

Правила общих разделов названы через **имена задач** (`fmt`, `lint`, `types`, `test`, `cov`, `docs`, `criteria`, `commit`, `build`, `e2e`, `mut`, `audit`, `secrets`, `gate`). Команды стека записаны один раз в таблице раздела 2.

### Параметры проекта

| параметр                           | значение                                                                              |
| ---------------------------------- | ------------------------------------------------------------------------------------- |
| имя проекта                        | Fleet (система контроля технического состояния автопарка)                             |
| язык исходника `tech.md`           | ru                                                                                    |
| язык продукта                      | ru, продукт одноязычный                                                               |
| языки документов                   | en (исходники README, CONTRIBUTING, SECURITY, CHANGELOG), ru (переводы, слайс L)      |
| язык продукта по умолчанию         | ru                                                                                    |
| профиль стека                      | свой: C#, .NET, WPF, раздел 2 (профили приложения A шаблона удалены)                  |
| версия рантайма или компилятора    | .NET 10 (LTS), версия SDK в `global.json`                                             |
| запуск задач                       | just (`justfile`)                                                                     |
| платформа CI                       | GitHub Actions, все задачи на `windows-latest`                                        |
| способ поставки                    | десктопное приложение Windows x64: архив self-contained                               |
| есть пользовательский интерфейс    | да, окна WPF                                                                          |
| есть пользователи и аутентификация | да: механик и администратор входят в приложение по паролю; водитель входа не имеет    |
| локализация                        | отложена до слайса L, режим в шапке файла                                             |
| лицензия                           | MIT                                                                                   |

---

## 1. Проект

Fleet это десктопное приложение для оперативного контроля технического состояния автопарка. Водитель сканирует QR-код на автомобиле, в телефоне открывается уже готовая Google Форма с подставленным номером автомобиля, он выбирает категорию неисправности, описывает проблему, указывает срочность и при желании прикладывает фото или видео. Ответ формы попадает в Google Таблицу. Приложение по кнопке (и по таймеру) переносит новые строки таблицы в базу PostgreSQL как заявки. Механик принимает заявку, фиксирует диагностику и ремонт, закрывает её. Администратор (руководитель) смотрит аналитику и повторяющиеся неисправности, ведёт автомобили, категории и пользователей. История неисправностей автомобиля накапливается сама из закрытых заявок.

Цель: готовый продукт, а не MVP. Он закрывает весь список функций ниже, переживает обновления и сбои сети и базы, имеет документацию и релизный конвейер. Не цели: собственная форма для водителя или веб-интерфейс (используется Google Форма), хранение вложений (они остаются в Google Диске, в базе только ссылка), складской учёт запчастей и закупки (остаются во внешней системе, например в 1С), бухгалтерия, путевые листы, GPS и телематика, интеграция с 1С, учёт водителей как сущностей, мобильное приложение, уведомления вне приложения (письма, SMS, push), экспорт в XLSX и PDF (только CSV), несколько предприятий в одной установке, работа без сети и без базы, автообновление приложения, резервное копирование внутри приложения (это задача администратора базы, в README дана команда `pg_dump`).

Список функций (каждая станет слайсом раздела 15):

1. Вход и роли: механик и администратор, управление пользователями, настройки подключения (слайс 1).
2. Справочники: автомобили, категории неисправностей, печать QR-кода автомобиля со ссылкой на форму (слайс 2).
3. Импорт заявок из Google Таблицы в базу, вручную и по таймеру (слайс 3).
4. Обработка заявок механиком: список, фильтры, диагностика, ремонт, статусы (слайс 4).
5. Карточка автомобиля, история неисправностей, повторяющиеся неисправности (слайс 5).
6. Уведомления: новая заявка, критическая, долго необработанная, повторяющаяся (слайс 6).
7. Аналитика для механика и администратора, экспорт в CSV (слайс 7).

Окружение и доверие: приложение работает на рабочих местах механика и администратора под Windows и подключается напрямую к PostgreSQL в сети предприятия. Google Таблицу оно читает через Google Sheets API от имени сервисного аккаунта (доступ только на чтение). Форму и таблицу создаёт и ведёт владелец, приложение их не меняет. Данные из таблицы приходят от анонимных водителей и считаются недоверенными. Угрозы: подмена или порча строк таблицы, вредоносные ссылки в поле вложения, формулы в CSV, утечка пароля базы и ключа сервисного аккаунта, подбор пароля приложения. Пользователь с паролем базы и физический доступ к рабочему месту вне модели: права ролей в приложении ограничивают действия через интерфейс, но не заменяют права пользователя базы.

Нефункциональные требования. Каждое с числом или проверяемым условием, иначе слайс эксплуатационной готовности нечем проверять.

| требование           | значение                                                                                                                                              |
| -------------------- | ----------------------------------------------------------------------------------------------------------------------------------------------------- |
| объём данных         | 500 автомобилей и 20000 заявок без деградации                                                                                                         |
| время отклика        | открытие списка заявок (страница 20 строк) при 20000 заявок за 300 мс; старт приложения до окна входа за 3 с; эталон: 4 vCPU, 8 ГБ RAM, PostgreSQL рядом |
| импорт               | 1000 новых строк за 10 с, повторный импорт 20000 уже загруженных строк за 5 с (без учёта времени сети)                                                |
| параллелизм          | до 5 одновременно работающих копий приложения; два одновременных импорта не создают дублей                                                            |
| платформы            | Windows 10 22H2 и Windows 11 x64, PostgreSQL 16 и новее, экран от 1280 на 720, масштаб 100–200%                                                       |
| устойчивость         | недоступная база или таблица не роняет приложение: окно показывает ошибку и даёт повторить, данные не теряются                                         |
| обновление           | с любой предыдущей версии той же major-линии, миграции только вперёд, файл настроек прежних версий читается                                           |
| резервная копия      | `pg_dump` по расписанию планировщика Windows, порядок в README                                                                                        |
| наблюдаемость        | файловый журнал JSON `%LOCALAPPDATA%\Fleet\logs`, ротация по дням, хранится 14 дней                                                                   |

Не-цели защищают от разрастания. Каждый пункт «не делать» в слайсах следует отсюда или из ограничений слайса.

---

## 2. Стек

- Рантайм: .NET 10 (LTS), версия SDK записана в `global.json`. `Fleet.Core`, `Fleet.Data`, `Fleet.Sheets`, `Fleet.Presentation` собираются под `net10.0`, `Fleet.App` под `net10.0-windows` (WPF).
- Язык и интерфейс: C# 14, WPF, шаблон MVVM. Логика окон лежит в `Fleet.Presentation` (модели представления без ссылок на WPF), разметка в `Fleet.App`.
- Хранилище: PostgreSQL 16 и новее. Параметры подключения записаны в файле настроек.
- Источник заявок: Google Таблица с ответами формы, чтение через Google Sheets API от сервисного аккаунта.
- Зависимости (версии в `Directory.Packages.props`): `Npgsql.EntityFrameworkCore.PostgreSQL`, `EFCore.NamingConventions`, `Microsoft.EntityFrameworkCore.Design` (только для миграций), `Isopoh.Cryptography.Argon2` (хеши паролей), `QRCoder` (QR в PNG), `Google.Apis.Sheets.v4`, `CommunityToolkit.Mvvm`, `Microsoft.Extensions.DependencyInjection`, `Serilog`, `Serilog.Sinks.File`, `Serilog.Formatting.Compact`, `System.Security.Cryptography.ProtectedData` (DPAPI). Тесты: `xunit`, `xunit.runner.visualstudio`, `FsCheck.Xunit`, `coverlet.collector`, `FlaUI.Core`, `FlaUI.UIA3`, `Microsoft.CodeAnalysis.BannedApiAnalyzers`. Инструменты в `.config/dotnet-tools.json`: `dotnet-ef`, `dotnet-stryker`. Новая зависимость появляется только через `CONTRACT GAP`. Запрещены: ASP.NET Core, Entity Framework вне `Fleet.Data`, Dapper и другие библиотеки доступа к данным, AutoMapper, MediatR, сторонние наборы элементов управления WPF, любые сетевые клиенты кроме Google Sheets API.
- Файл настроек (часть контракта): `%APPDATA%\Fleet\settings.json`, путь можно переопределить переменной окружения `FLEET_SETTINGS_PATH` (для тестов и нескольких профилей). Пароль базы хранится только в зашифрованном виде (DPAPI, область `CurrentUser`).

| поле настроек                    | назначение                                                                                                    | по умолчанию                 |
| -------------------------------- | ------------------------------------------------------------------------------------------------------------- | ---------------------------- |
| `database.host`                  | адрес сервера PostgreSQL                                                                                      | нет, обязательно             |
| `database.port`                  | порт                                                                                                          | `5432`                       |
| `database.name`                  | имя базы                                                                                                      | нет, обязательно             |
| `database.user`                  | пользователь                                                                                                  | нет, обязательно             |
| `database.passwordProtected`     | пароль, зашифрованный DPAPI, base64                                                                           | нет, обязательно             |
| `sheet.spreadsheetId`            | идентификатор Google Таблицы                                                                                  | нет, обязательно             |
| `sheet.tabName`                  | имя листа с ответами                                                                                          | `Ответы на форму (1)`        |
| `sheet.serviceAccountKeyPath`    | путь к JSON-ключу сервисного аккаунта                                                                         | нет, обязательно             |
| `sheet.timeZone`                 | часовой пояс таблицы, идентификатор IANA (например `Asia/Novokuznetsk`)                                       | нет, обязательно             |
| `sheet.headers`                  | названия столбцов: `timestamp`, `vehicle`, `category`, `description`, `urgency`, `attachment`                  | значения из `SheetHeaders.cs`|
| `form.urlTemplate`               | ссылка на форму с подстановкой `{fleetNumber}`, из неё строится QR                                            | нет, обязательно             |
| `import.autoMinutes`             | период автоимпорта в минутах, `0` отключает, допустимо `0` или от 1 до 1440                                   | `5`                          |
| `alerts.staleHours`              | через сколько часов заявка в статусе `new` считается необработанной, от 1 до 720                              | `4`                          |
| `display.timeZone`               | часовой пояс показа времени, идентификатор IANA                                                               | значение `sheet.timeZone`    |

Переменные окружения: `FLEET_SETTINGS_PATH` (путь к файлу настроек, по умолчанию как выше) и `FLEET_TEST_DB` (строка подключения администратора PostgreSQL для тестов, схема на каждый тест, только для тестов).

Команды проверок. Имена задач одинаковы в любом стеке. Каждая задача запускается через `just`.

| задача      | что делает                                                           | команда                                                                                                                                   |
| ----------- | -------------------------------------------------------------------- | ----------------------------------------------------------------------------------------------------------------------------------------- |
| `fmt`       | проверка форматирования без правки                                   | `dotnet format --verify-no-changes`                                                                                                       |
| `fmt-write` | форматирование с правкой                                             | `dotnet format`                                                                                                                           |
| `lint`      | статический анализ, включая правила безопасности раздела 18          | `dotnet format analyzers --verify-no-changes --severity warn` и `dotnet run --project scripts/Fleet.Checks -- forbidden`                  |
| `types`     | компиляция без запуска, предупреждения как ошибки                    | `dotnet build -c Release -warnaserror` (включены `Nullable`, `AnalysisLevel=latest-recommended`)                                          |
| `test`      | unit, integration и property тесты                                   | `dotnet test tests/Fleet.Tests -c Release`                                                                                                |
| `cov`       | те же тесты с покрытием и порогами раздела 9                         | `dotnet test tests/Fleet.Tests -c Release --collect:"XPlat Code Coverage"` и `dotnet run --project scripts/Fleet.Checks -- coverage`      |
| `docs`      | `check-docs` (раздел 17)                                             | `dotnet run --project scripts/Fleet.Checks -- check-docs`                                                                                 |
| `criteria`  | `check-criteria` (раздел 9)                                          | `dotnet run --project scripts/Fleet.Checks -- check-criteria`                                                                             |
| `commit`    | `check-commit-msg` (раздел 11)                                       | `dotnet run --project scripts/Fleet.Checks -- check-commit-msg <файл сообщения>`                                                          |
| `build`     | сборка поставляемого артефакта                                       | `dotnet publish src/Fleet.App -c Release -r win-x64 --self-contained -o artifacts/app`                                                    |
| `e2e`       | UI-тесты собранного приложения                                       | `dotnet test e2e/Fleet.UiTests -c Release` (FlaUI, UI Automation)                                                                         |
| `mut`       | мутационное тестирование чистых модулей                              | `dotnet stryker --config-file stryker-config.json` (проект `Fleet.Core`)                                                                  |
| `audit`     | уязвимости зависимостей                                              | `dotnet restore --force-evaluate` (в `Directory.Build.props` включён `NuGetAudit`, уровень `high`, `NU1903` и `NU1904` как ошибки)        |
| `secrets`   | поиск секретов в репозитории и истории                               | `gitleaks detect`                                                                                                                         |
| `hooks`     | установка git-хуков                                                  | `lefthook install`                                                                                                                        |
| `gate`      | составная: `fmt`, `lint`, `types`, `docs`, `criteria`, `cov`         | составная                                                                                                                                 |
| `gate-full` | составная: `gate`, `build`, `e2e`                                    | составная                                                                                                                                 |

Детали стека: до слайса 0B задача `lint` состоит только из первой команды, вторую (`forbidden`) добавляет слайс 0B; пороги покрытия проверяет команда `coverage` по отчёту Cobertura; запреты `skip` и `only` задаёт правило `xUnit1004` уровня error в `.editorconfig`; запрет сырого SQL из строк задают `Microsoft.CodeAnalysis.BannedApiAnalyzers` (`BannedSymbols.txt`) и правило `EF1002`; запрет `TODO`, `FIXME`, `NotImplementedException` проверяет `forbidden`; property-тесты на `FsCheck`.

Скрипты `check-docs`, `check-criteria`, `check-commit-msg`, `coverage`, `forbidden` живут в `scripts/Fleet.Checks` на C#. Поведение описано в разделах 9, 11 и 17, у каждого есть собственные тесты (слайс 0B).

---

## 3. Структура папок

```
.github/
  workflows/ci.yml, release.yml    ci: gate, e2e, audit, secrets, mutation, load, links; release по тегу
  dependabot.yml                   NuGet и GitHub Actions
  ISSUE_TEMPLATE/, pull_request_template.md    только английский
global.json                        версия SDK
Directory.Build.props              анализаторы, предупреждения как ошибки, NuGetAudit, lock-файлы
Directory.Packages.props           центральное управление версиями пакетов
.editorconfig                      форматирование, уровни правил анализаторов
BannedSymbols.txt                  запрещённые API (раздел 18)
.config/dotnet-tools.json          dotnet-ef, dotnet-stryker
stryker-config.json
lefthook.yml                       pre-commit, commit-msg, pre-push
justfile                           задачи раздела 2
.gitignore
LICENSE
tech.md                            без переводов (раздел 17)
README.md, CONTRIBUTING.md, SECURITY.md, CHANGELOG.md   + *.ru.md, создаёт слайс L
Fleet.sln
src/
  Fleet.Core/                      чистая логика, без ввода-вывода
    Fleet.Core.csproj
    Types.cs                       типы приложения (раздел 4)
    Errors.cs                      ErrorCode, Result<T>
    Validation.cs                  раздел 8
    Text.cs                        Fold, NormalizePlate, NaturalCompare, PreviewLine
    Format.cs                      FormatInstant, FormatDuration
    SafeLink.cs                    проверка ссылок на вложения (раздел 18)
    FormLink.cs                    ссылка на форму из шаблона и номера автомобиля
    SheetHeaders.cs                названия столбцов и значения срочности по умолчанию
    ImportRules.cs                 разбор строки таблицы в заявку, ImportKey
    SettingsRules.cs               проверка файла настроек
    StatusRules.cs                 допустимые переходы статусов и обязательные поля
    RepeatRule.cs                  правило повторяющейся неисправности
    VehicleStateRule.cs            производное состояние автомобиля
    Permissions.cs                 матрица прав раздела 4
    LoginThrottle.cs               ограничение попыток входа
    Analytics.cs                   расчёт показателей аналитики
    CsvWriter.cs                   CSV с защитой от формул
  Fleet.Data/
    Fleet.Data.csproj
    Entities.cs                    классы строк таблиц
    FleetDbContext.cs
    Mapper.cs                      единственное место преобразования перечислений и времени
    FleetStore.cs                  IFleetStore и реализация (раздел 5)
    Migrations/                    файлы создаёт dotnet-ef: <метка>_Initial.cs и дальше, FleetDbContextModelSnapshot.cs
    Seed.cs                        категории по умолчанию
  Fleet.Sheets/
    Fleet.Sheets.csproj
    ISheetSource.cs                источник строк и SheetException
    SheetParser.cs                 ответ Sheets API в SheetRow, проверка заголовков
    GoogleSheetSource.cs           чтение через Google Sheets API
    ImportService.cs               перенос строк таблицы в базу
  Fleet.Presentation/
    Fleet.Presentation.csproj
    ViewModelBase.cs
    Services.cs                    IClock, INavigator, IDialogs, IFileSaver, ILauncher, ISettingsStore, ISecretProtector
    Session.cs                     текущий пользователь и вход
    Passwords.cs                   хеширование и проверка argon2id
    I18n/
      MessageKey.cs, Messages.ru.cs, Translator.cs
    Jobs/
      ImportJob.cs, StaleJob.cs, NotificationPoller.cs
    ViewModels/                    по одной модели на окно: Login, FirstRun, Settings, Shell, Requests, RequestDetails,
                                   Vehicles, VehicleEdit, VehicleDetails, VehicleQr, Categories, History,
                                   Notifications, Analytics, Users, UserEdit, Import
  Fleet.App/
    Fleet.App.csproj               сборка Fleet.exe
    App.xaml, App.xaml.cs          запуск, DI, обработчик необработанных исключений
    app.manifest                   PerMonitorV2, совместимость с Windows 10 и 11
    Services/                      WindowsDialogs, WindowsFileSaver, WindowsLauncher, DpapiProtector, JsonSettingsStore, LogSetup
    Styles/Theme.xaml              цвета, шрифты, стили элементов
    Controls/                      LabeledTextBox, LabeledComboBox, LabeledPasswordBox, StatusBadge, Notice,
                                   PagerBar, ConfirmDialog, PageTitle
    Views/                         XAML по одному на модель представления: LoginWindow, FirstRunWindow, SettingsWindow,
                                   MainWindow, RequestsView, RequestDetailsView, VehiclesView, VehicleEditDialog,
                                   VehicleDetailsView, VehicleQrDialog, CategoriesView, HistoryView, NotificationsView,
                                   AnalyticsView, UsersView, UserEditDialog, ImportView
tests/
  Fleet.Tests/
    Helpers/                       StoreFixture, Builders, FakeClock, FakeSheetSource, FakeDialogs, FakeLauncher
    ValidationTests.cs, TextTests.cs, FormatTests.cs, SafeLinkTests.cs, FormLinkTests.cs, SettingsRulesTests.cs,
    StatusRulesTests.cs, RepeatRuleTests.cs, VehicleStateRuleTests.cs, PermissionsTests.cs,
    LoginThrottleTests.cs, AnalyticsTests.cs, CsvWriterTests.cs,
    ImportRulesTests.cs, SheetParserTests.cs, ImportServiceTests.cs, ImportStoreTests.cs, ImportJobTests.cs,
    DbTests.cs, MapperTests.cs, StoreTests.cs, I18nTests.cs, LintRulesTests.cs, SeedTests.cs,
    LoginTests.cs, PasswordsTests.cs, UsersTests.cs, SettingsTests.cs,
    VehiclesTests.cs, CategoriesTests.cs, RequestsTests.cs,
    VehicleCardTests.cs, HistoryTests.cs, NotificationsTests.cs, AnalyticsViewTests.cs, ExportTests.cs,
    FaultsTests.cs, LoggingTests.cs, UpgradeTests.cs, LimitsTests.cs, DocsEnvTests.cs,
    CriteriaCheckTests.cs, DocsCheckTests.cs, CommitMsgCheckTests.cs, CoverageCheckTests.cs, ForbiddenCheckTests.cs
    Fixtures/                      база и файл настроек предыдущего релиза для UpgradeTests
e2e/
  Fleet.UiTests/
    Harness/AppHost.cs             запуск Fleet.exe с отдельными настройками и схемой, поиск окон
    SmokeTests.cs, SettingsProtectionTests.cs, AccessibilityTests.cs, KeyboardTests.cs
    FirstRunTests.cs, MechanicFlowTests.cs, AdminFlowTests.cs, ImportFlowTests.cs, empty.Tests.cs, LoadTests.cs
scripts/
  Fleet.Checks/
    Fleet.Checks.csproj
    Program.cs                     разбор команд
    CriteriaCheck.cs, DocsCheck.cs, CommitMsgCheck.cs, CoverageCheck.cs, ForbiddenCheck.cs
```

Правила размещения:

- Слои не перескакивают: `Fleet.Core` ничего не знает о других проектах; `Fleet.Data` и `Fleet.Sheets` зависят только от `Fleet.Core`; `Fleet.Presentation` зависит от `Core`, `Data`, `Sheets`; `Fleet.App` зависит от `Presentation`. Окна и модели представления не обращаются к `DbContext` напрямую, любой доступ к данным идёт через `IFleetStore`.
- Запросы и работа с драйвером хранилища живут только в `Fleet.Data`. Единственное исключение: тест миграций готовит старое состояние хранилища запросами.
- Чистая логика (валидация, форматирование, разбор строк таблицы, правила статусов, права) лежит в `Fleet.Core`, не имеет ввода-вывода и тестируется без хранилища.
- В XAML и в коде `Fleet.App` нет бизнес-логики: окно только привязывает данные и команды модели представления.
- Тексты интерфейса лежат только в `I18n/Messages.ru.cs`.
- Файлы сверх этого дерева не создаются. Нужен новый файл: `CONTRACT GAP`. Файлы миграций создаёт `dotnet-ef` и они входят в дерево.

---

## 4. Контракт данных (заморожен после слайса 0A)

Имена в таблицах это имена свойств C# (PascalCase). Колонка в PostgreSQL получает то же имя в snake_case правилом `UseSnakeCaseNamingConvention` (`CreatedAt` это `created_at`). Таблицы называются во множественном числе в snake_case (`users`, `status_changes`). Других вариантов имён нет.

Сущность `User` (таблица `users`):

| поле           | тип хранилища | ограничения                                                |
| -------------- | ------------- | ---------------------------------------------------------- |
| `Id`           | bigint        | первичный ключ, `GENERATED ALWAYS AS IDENTITY`             |
| `Login`        | text          | не пусто, уникален, хранится в виде `Text.Fold(login)`     |
| `DisplayName`  | text          | не пусто, до 100 кодовых точек                             |
| `Role`         | text          | `mechanic` или `admin` (CHECK)                             |
| `PasswordHash` | text          | строка argon2id в кодировке PHC, наружу не отдаётся        |
| `IsActive`     | boolean       | не null                                                    |
| `CreatedAt`    | timestamptz   | не null, UTC                                               |

Сущность `Vehicle` (таблица `vehicles`):

| поле            | тип хранилища | ограничения                                                          |
| --------------- | ------------- | -------------------------------------------------------------------- |
| `Id`            | bigint        | первичный ключ, identity                                             |
| `FleetNumber`   | text          | не пусто, до 10 кодовых точек, уникален по `Fold`; по нему форма находит автомобиль |
| `PlateNumber`   | text          | хранится в виде `Text.NormalizePlate`, до 15 кодовых точек, уникален |
| `Make`          | text          | не пусто, до 50 кодовых точек                                        |
| `Model`         | text          | не пусто, до 50 кодовых точек                                        |
| `MileageKm`     | integer       | null или от 0 до 9999999                                             |
| `LastServiceOn` | date          | null                                                                 |
| `IsActive`      | boolean       | не null                                                              |
| `CreatedAt`     | timestamptz   | не null, UTC                                                         |

Сущность `Category` (таблица `categories`):

| поле       | тип хранилища | ограничения                                          |
| ---------- | ------------- | ---------------------------------------------------- |
| `Id`       | bigint        | первичный ключ, identity                             |
| `Name`     | text          | не пусто, до 50 кодовых точек, уникален по `Fold`    |
| `IsActive` | boolean       | не null                                              |

Сущность `Request` (таблица `requests`, заявка о неисправности):

| поле             | тип хранилища | ограничения                                                                                           |
| ---------------- | ------------- | ----------------------------------------------------------------------------------------------------- |
| `Id`             | bigint        | первичный ключ, identity, он же номер заявки                                                          |
| `VehicleId`      | bigint        | внешний ключ на `vehicles`, `ON DELETE RESTRICT`                                                      |
| `CategoryId`     | bigint        | внешний ключ на `categories`, `ON DELETE RESTRICT`                                                    |
| `Description`    | text          | не пусто, до 1000 кодовых точек                                                                       |
| `Urgency`        | text          | `low`, `medium`, `high` (CHECK)                                                                       |
| `Status`         | text          | `new`, `accepted`, `diagnosing`, `needs_repair`, `in_repair`, `waiting`, `checking`, `closed`, `rejected` (CHECK) |
| `DiagnosisText`  | text          | null, до 2000 кодовых точек                                                                           |
| `WorkDoneText`   | text          | null, до 2000 кодовых точек                                                                           |
| `PartsNote`      | text          | null, до 500 кодовых точек                                                                            |
| `RejectReason`   | text          | null, до 500 кодовых точек                                                                            |
| `AssignedUserId` | bigint        | null, внешний ключ на `users`                                                                         |
| `AttachmentUrl`  | text          | null, ссылка на фото или видео в Google Диске, прошла `SafeLink`, до 500 символов                     |
| `ImportKey`      | text          | не null, уникален, hex SHA-256 строки таблицы (правило в слайсе 3)                                    |
| `SourceRow`      | integer       | не null, номер строки в таблице на момент импорта, справочно                                          |
| `CreatedAt`      | timestamptz   | не null, UTC, момент отправки формы водителем (из столбца «Отметка времени»)                          |
| `ImportedAt`     | timestamptz   | не null, UTC, момент переноса в базу                                                                  |
| `UpdatedAt`      | timestamptz   | не null, UTC                                                                                          |
| `ClosedAt`       | timestamptz   | null, заполняется при переходе в `closed`                                                             |

Сущность `StatusChange` (таблица `status_changes`, журнал статусов):

| поле         | тип хранилища | ограничения                                                          |
| ------------ | ------------- | -------------------------------------------------------------------- |
| `Id`         | bigint        | первичный ключ, identity                                             |
| `RequestId`  | bigint        | внешний ключ на `requests`                                           |
| `FromStatus` | text          | null для первой записи                                               |
| `ToStatus`   | text          | не null, значение из набора статусов `Request`                       |
| `UserId`     | bigint        | null (создание водителем), внешний ключ на `users`                   |
| `At`         | timestamptz   | не null, UTC; у первой записи равен `Request.CreatedAt`              |

Сущность `Notification` (таблица `notifications`):

| поле        | тип хранилища | ограничения                                                     |
| ----------- | ------------- | --------------------------------------------------------------- |
| `Id`        | bigint        | первичный ключ, identity                                        |
| `UserId`    | bigint        | внешний ключ на `users`, `ON DELETE CASCADE`                    |
| `RequestId` | bigint        | внешний ключ на `requests`                                      |
| `Kind`      | text          | `new_request`, `critical`, `stale`, `repeat` (CHECK)            |
| `CreatedAt` | timestamptz   | не null, UTC                                                    |
| `ReadAt`    | timestamptz   | null                                                            |

Сущность `ImportRun` (таблица `import_runs`, журнал переносов из таблицы):

| поле         | тип хранилища | ограничения                                                                       |
| ------------ | ------------- | --------------------------------------------------------------------------------- |
| `Id`         | bigint        | первичный ключ, identity                                                          |
| `StartedAt`  | timestamptz   | не null, UTC                                                                      |
| `FinishedAt` | timestamptz   | не null, UTC                                                                      |
| `UserId`     | bigint        | null (автоимпорт), внешний ключ на `users`                                        |
| `RowsRead`   | integer       | не null, не меньше 0                                                              |
| `Imported`   | integer       | не null, не меньше 0                                                              |
| `Skipped`    | integer       | не null, строки, которые уже были загружены                                       |
| `Failed`     | integer       | не null, строки с ошибкой                                                         |
| `ErrorCode`  | text          | null, код ошибки всего запуска (`sheet_unavailable` и другие из раздела 8)        |
| `Log`        | text          | null, до 4000 символов, строки вида `<строка>:<код>`, по одной на строку таблицы  |

Индексы: `requests(Status, Urgency, CreatedAt)`, `requests(VehicleId, CategoryId, CreatedAt)`, `status_changes(RequestId, At)`, `notifications(UserId, ReadAt, CreatedAt)`, `import_runs(StartedAt)`. Уникальный индекс `requests(ImportKey)` исключает повторную загрузку. Уникальный индекс `notifications(UserId, RequestId, Kind)` исключает дубли уведомлений.

Типы приложения (`src/Fleet.Core/Types.cs`, `Errors.cs`):

```csharp
global using Instant = System.DateTimeOffset;   // всегда UTC, Offset == TimeSpan.Zero

public enum Role { Mechanic, Admin }
public enum Urgency { Low, Medium, High }
public enum RequestStatus { New, Accepted, Diagnosing, NeedsRepair, InRepair, Waiting, Checking, Closed, Rejected }
public enum NotificationKind { NewRequest, Critical, Stale, Repeat }
public enum VehicleState { Ok, Attention, InRepair }          // производное, не хранится

public sealed record User(long Id, string Login, string DisplayName, Role Role, bool IsActive, Instant CreatedAt);
public sealed record UserCredentials(User User, string PasswordHash);
public sealed record Vehicle(long Id, string FleetNumber, string PlateNumber, string Make, string Model,
    int? MileageKm, DateOnly? LastServiceOn, bool IsActive, Instant CreatedAt);
public sealed record Category(long Id, string Name, bool IsActive);
public sealed record Request(long Id, long VehicleId, long CategoryId, string Description, Urgency Urgency,
    RequestStatus Status, string? DiagnosisText, string? WorkDoneText, string? PartsNote, string? RejectReason,
    long? AssignedUserId, string? AttachmentUrl, string ImportKey, int SourceRow,
    Instant CreatedAt, Instant ImportedAt, Instant UpdatedAt, Instant? ClosedAt);
public sealed record StatusChange(long Id, long RequestId, RequestStatus? FromStatus, RequestStatus ToStatus,
    long? UserId, Instant At);
public sealed record Notification(long Id, long UserId, long RequestId, NotificationKind Kind,
    Instant CreatedAt, Instant? ReadAt);
public sealed record ImportRun(long Id, Instant StartedAt, Instant FinishedAt, long? UserId, int RowsRead,
    int Imported, int Skipped, int Failed, ErrorCode? ErrorCode, string? Log);

// входные данные
public sealed record NewUser(string Login, string DisplayName, Role Role);
public sealed record VehicleInput(string FleetNumber, string PlateNumber, string Make, string Model,
    int? MileageKm, DateOnly? LastServiceOn);
public sealed record StatusChangeInput(long UserId, RequestStatus To, string? DiagnosisText,
    string? WorkDoneText, string? PartsNote, string? RejectReason);

// импорт из таблицы
public sealed record SheetRow(int RowNumber, double? TimestampSerial, string? Vehicle, string? Category,
    string? Description, string? Urgency, string? AttachmentUrl);          // значения ячеек, уже приведённые к строкам
public sealed record ImportedRequest(string ImportKey, int SourceRow, long VehicleId, long CategoryId,
    string Description, Urgency Urgency, string? AttachmentUrl, Instant ReportedAt);
public sealed record RowIssue(int RowNumber, ErrorCode Code);               // ошибка строки, либо предупреждение LinkDropped
public sealed record ImportSummary(int RowsRead, int Imported, int Skipped, int Failed, ErrorCode? Error,
    IReadOnlyList<RowIssue> Issues);
public sealed record InsertResult(int Inserted, int Skipped);
public sealed record ImportRunInput(Instant StartedAt, Instant FinishedAt, long? UserId, int RowsRead,
    int Imported, int Skipped, int Failed, ErrorCode? ErrorCode, string? Log);

// выходные данные
public sealed record RequestRow(long Id, string FleetNumber, string PlateNumber, string Make, string Model,
    string CategoryName, Urgency Urgency, RequestStatus Status, Instant CreatedAt);
public sealed record RequestDetails(Request Request, Vehicle Vehicle, Category Category,
    IReadOnlyList<StatusChange> Changes, string? AssignedDisplayName);
public sealed record Page<T>(IReadOnlyList<T> Items, int PageNumber, int PageCount, int Total);
public sealed record VehicleCard(Vehicle Vehicle, VehicleState State, IReadOnlyList<RequestRow> Open,
    IReadOnlyList<HistoryRow> LastFinished, IReadOnlyList<RepeatInfo> Repeating);
public sealed record RepeatInfo(long CategoryId, string CategoryName, int Count);
public sealed record HistoryRow(long RequestId, long VehicleId, string FleetNumber, string PlateNumber,
    string CategoryName, string Description, RequestStatus Status, Instant CreatedAt, Instant? ClosedAt);
public sealed record AnalyticsInput(IReadOnlyList<Vehicle> Vehicles, IReadOnlyList<Request> Requests,
    IReadOnlyList<StatusChange> Changes, IReadOnlyList<Category> Categories);

// фильтры (значения по умолчанию описаны в слайсах 4 и 5)
public sealed record RequestFilter(RequestStatus[]? Statuses, bool OpenOnly, Urgency? Urgency, long? CategoryId,
    string? Query, int PageNumber);
public sealed record HistoryFilter(long? VehicleId, long? CategoryId, int? PeriodDays, bool FinishedOnly, int PageNumber);

// настройки (раздел 2)
public sealed record DatabaseSettings(string Host, int Port, string Name, string User, string PasswordProtected);
public sealed record SheetHeaderNames(string Timestamp, string Vehicle, string Category, string Description,
    string Urgency, string Attachment);
public sealed record SheetSettings(string SpreadsheetId, string TabName, string ServiceAccountKeyPath,
    string TimeZone, SheetHeaderNames Headers);
public sealed record AppSettings(DatabaseSettings Database, SheetSettings Sheet, string FormUrlTemplate,
    int ImportAutoMinutes, int StaleHours, string DisplayTimeZone);
public sealed record SettingsIssue(string Field, ErrorCode Code);

// ошибки и результат
public enum ErrorCode { /* набор из раздела 8 */ }
public readonly record struct Result<T>(T? Value, ErrorCode? Error)
{
    public bool IsOk => Error is null;
}
```

Права. Матрица «роль, действие» это контракт, проверка идёт в `Permissions.Can(role, action)` перед каждой командой модели представления и в API данных не дублируется (раздел 18):

| действие                                                         | mechanic | admin |
| ---------------------------------------------------------------- | -------- | ----- |
| список и карточка заявок                                         | да       | да    |
| менять статус, диагностику и ремонт заявки                       | да       | нет   |
| список и карточка автомобилей, печать QR                         | да       | да    |
| менять `MileageKm` и `LastServiceOn`                             | да       | да    |
| создавать, править, деактивировать автомобили                    | нет      | да    |
| категории: создавать, переименовывать, деактивировать            | нет      | да    |
| история, аналитика, экспорт CSV                                  | да       | да    |
| запускать импорт из таблицы, смотреть журнал импорта             | да       | да    |
| свои уведомления                                                 | да       | да    |
| пользователи: создавать, править, деактивировать, менять пароль  | нет      | да    |
| настройки подключения и таблицы                                  | нет      | да    |

Правила, которые действуют в любом проекте:

- Имена едины для хранилища и кода по правилу выше. Имена в таблицах точные, варианты не придумываются.
- Время хранится в UTC (`timestamptz`). В тип приложения оно попадает как `Instant` с нулевым смещением, а в тексте и CSV записывается как ISO 8601 с `Z` (`2026-08-02T10:15:00Z`). Один маппер приводит значения драйвера к `Instant`. На экране время показывается в поясе `display.timeZone`, формат `dd.MM.yyyy HH:mm`.
- Перечисления хранятся строками из таблиц выше. Преобразует их одна функция-маппер в `Mapper.cs`, больше нигде. Неизвестное значение в БД даёт исключение маппера с названием поля.
- Версия схемы это число применённых миграций EF Core в таблице `__EFMigrationsHistory`. Изменение схемы это новая миграция через `CONTRACT GAP`, существующую миграцию не правят. Хранилище прошлых версий обновляется без потери данных. Хранилище новее приложения (в истории есть неизвестная миграция) не открывается: ошибка называет её идентификатор.
- Строки не удаляются: автомобили, категории и пользователи деактивируются флагом.
- Идентификаторы не переиспользуются (identity).
- Заявки в базу попадают только импортом из таблицы (слайс 3). Таблица остаётся источником истины для того, что написал водитель: приложение её не изменяет и не удаляет из неё строки.
- Поля и сущности, которых здесь нет, добавляются только через `CONTRACT GAP`.

---

## 5. API доступа к данным (заморожен после слайса 0A)

`src/Fleet.Data/FleetStore.cs` экспортирует только это:

```csharp
public enum StoreStatus { Ok, NotFound, Conflict }
public sealed record StoreResult<T>(StoreStatus Status, T? Value, ErrorCode? Code);

public interface IFleetStore : IAsyncDisposable
{
    // пользователи
    Task<IReadOnlyList<User>> ListUsers();
    Task<int> CountUsers();
    Task<User?> GetUser(long id);
    Task<UserCredentials?> FindCredentials(string loginKey);                                       // loginKey = Text.Fold(login)
    Task<StoreResult<User>> CreateUser(NewUser input, string passwordHash, Instant now);           // Conflict: login_taken
    Task<StoreResult<User>> UpdateUser(long id, string displayName, Role role);                    // Conflict: last_admin
    Task<StoreResult<User>> SetUserActive(long id, bool active);                                   // Conflict: last_admin
    Task<StoreResult<User>> SetPasswordHash(long id, string passwordHash);

    // автомобили и категории
    Task<IReadOnlyList<Vehicle>> ListVehicles(bool includeInactive);
    Task<Vehicle?> GetVehicle(long id);
    Task<StoreResult<Vehicle>> CreateVehicle(VehicleInput input, Instant now);                     // Conflict: fleet_number_taken | plate_taken
    Task<StoreResult<Vehicle>> UpdateVehicle(long id, VehicleInput input);                         // Conflict: те же коды
    Task<StoreResult<Vehicle>> UpdateVehicleUsage(long id, int? mileageKm, DateOnly? lastServiceOn);
    Task<StoreResult<Vehicle>> SetVehicleActive(long id, bool active);
    Task<IReadOnlyList<Category>> ListCategories(bool includeInactive);
    Task<Category?> GetCategory(long id);
    Task<StoreResult<Category>> CreateCategory(string name);                                       // Conflict: category_taken
    Task<StoreResult<Category>> RenameCategory(long id, string name);                              // Conflict: category_taken
    Task<StoreResult<Category>> SetCategoryActive(long id, bool active);

    // импорт
    Task<InsertResult> InsertImported(IReadOnlyList<ImportedRequest> rows, Instant now);           // одна транзакция, блокировка, пропуск известных ImportKey
    Task RecordImportRun(ImportRunInput run);
    Task<IReadOnlyList<ImportRun>> ListImportRuns(int limit);

    // заявки
    Task<Page<RequestRow>> ListRequests(RequestFilter filter);
    Task<RequestDetails?> GetRequest(long id);
    Task<StoreResult<RequestDetails>> ChangeStatus(long id, StatusChangeInput input, Instant now); // Conflict: transition_not_allowed
    Task<VehicleCard?> GetVehicleCard(long vehicleId, Instant now);
    Task<Page<HistoryRow>> ListHistory(HistoryFilter filter, Instant now);
    Task<IReadOnlyList<HistoryRow>> ExportHistory(HistoryFilter filter, Instant now, int limit);

    // уведомления
    Task<Page<Notification>> ListNotifications(long userId, int pageNumber);
    Task<int> CountUnread(long userId);
    Task<StoreResult<Notification>> MarkRead(long userId, long id, Instant now);
    Task MarkAllRead(long userId, Instant now);
    Task<int> ScanStale(Instant now, int staleHours);                                              // число созданных уведомлений

    // аналитика и служебное
    Task<AnalyticsInput> LoadAnalyticsInput(Instant from, Instant to);
    Task<int> SchemaVersion();
    Task<bool> Ping();
}
```

Правила, которые действуют в любом проекте:

- Функции принимают уже валидные данные. Валидацию делает слой выше до вызова.
- Ожидаемое отсутствие (нет сущности с таким id) это обычный результат (`null` или `StoreStatus.NotFound`), а не исключение. Изменение несуществующей сущности ничего не создаёт. Конфликт уникальности возвращается как `StoreStatus.Conflict` с кодом, а не исключением.
- Изменение флага и повтор уже достигнутого состояния ничего не меняют и не падают.
- Запросы идут только через LINQ и `FromSql`, `ExecuteSql` с интерполяцией (EF Core параметризует её). Методы `FromSqlRaw`, `ExecuteSqlRaw` и конкатенация данных в запросе запрещены (анализатор, раздел 18).
- Операция из нескольких запросов идёт в одной транзакции. `InsertImported` вместе с журналом статусов и уведомлениями это одна транзакция. Начало транзакции берёт `pg_advisory_xact_lock` с постоянным ключом приложения, поэтому два клиента импортируют по очереди, а не вперемешку.
- `IDbContextFactory<FleetDbContext>` создаётся один раз при запуске из параметров настроек. `DisposeAsync` закрывает пул. Тест открывает хранилище с явной строкой подключения и закрывает его сам.
- При открытии применяются миграции под рекомендательной (advisory) блокировкой PostgreSQL, чтобы два клиента не мигрировали одновременно.
- Поиск и сравнение строк: обе стороны проходят `Text.Fold` (NFC и приведение регистра независимо от локали процесса). Спецсимволы запроса (`%`, `_`, `\`, `'`, `;`) ищутся как обычные. Отбор по `Query` идёт в коде над строками, которые вернули остальные условия: сравнение PostgreSQL зависит от локали сервера и не знает нужных алфавитов.
- Тесты получают свежую схему на каждый тест: `FLEET_TEST_DB` задаёт администраторское подключение, хелпер создаёт схему со случайным именем, применяет миграции и удаляет схему после теста.

---

## 6. Интерфейс

Приложение состоит из окон WPF. Все окна открывает `INavigator`, диалоги подтверждения и выбора файла вызываются через `IDialogs` и `IFileSaver`, поэтому модели представления тестируются без окон.

Общие элементы управления лежат в `src/Fleet.App/Controls/` и используются во всех слайсах. Свой элемент вместо общего в окнах не пишется.

| элемент            | свойства                                                                                              |
| ------------------ | ----------------------------------------------------------------------------------------------------- |
| `LabeledTextBox`   | `Label`, `Text`, `Error`, `MaxLength`, `IsRequired`, `AutomationId`                                    |
| `LabeledComboBox`  | `Label`, `Items`, `SelectedItem`, `Error`, `IsRequired`, `AutomationId`                                |
| `LabeledPasswordBox` | `Label`, `Error`, пароль не привязывается к свойству-строке, читается командой                       |
| `StatusBadge`      | `Status` (`RequestStatus`), выводит название из словаря и форму, не только цвет                        |
| `Notice`           | `Kind` (`Info`, `Success`, `Error`), `Text`, роль объявляется средствам чтения с экрана                |
| `PagerBar`         | `PageNumber`, `PageCount`, команды «назад» и «вперёд»                                                  |
| `ConfirmDialog`    | `Title`, `Message`, `ConfirmText`; кнопка отмены по умолчанию, Esc отменяет                            |
| `PageTitle`        | `Text`, единственный заголовок раздела в окне                                                          |

Требования ко всем элементам (раздел 19):

- Поле ввода связано с подписью (`AutomationProperties.LabeledBy`), при ошибке текст ошибки читается вместе с полем.
- Опасность не передаётся только цветом: текст называет действие.
- Область нажатия не меньше 24 на 24 эффективных пикселя, у интерактивных элементов виден фокус.
- Тексты элементы получают свойствами. Своих строк у них нет.
- Отдельного окна-витрины элементов нет. Элемент, который не используется ни одним слайсом, не пишется.

Главное окно (`MainWindow`) содержит левое меню разделов, область содержимого, имя пользователя, кнопку «Выйти» и счётчик непрочитанных уведомлений. Меню показывает только разделы, доступные роли.

---

## 7. Окна и действия

Вместо маршрутов у настольного приложения окна, пункты меню и команды. Таблица ниже это контракт: окно, что делает (кто), действия.

| окно или раздел меню                | что делает (кто)                                                                                        | действия (команды)                                                               |
| ----------------------------------- | ------------------------------------------------------------------------------------------------------- | -------------------------------------------------------------------------------- |
| `FirstRunWindow`                    | создаёт первого администратора, если в базе нет пользователей (все)                                     | `Create` (логин, имя, пароль)                                                    |
| `LoginWindow`                       | вход (все)                                                                                              | `SignIn`, `OpenSettings`                                                         |
| `SettingsWindow`                    | настройки подключения и таблицы (admin; при первом запуске, пока настроек нет, любой)                   | `TestDatabase`, `TestSheet`, `Save`                                              |
| `MainWindow`                        | оболочка с меню (mechanic, admin)                                                                       | `Navigate`, `SignOut`                                                            |
| «Заявки», `RequestsView`            | список заявок (mechanic, admin), фильтры `status`, `urgency`, `category`, `query`, страница             | `Refresh`, `Open`, `NextPage`, `PreviousPage`                                    |
| `RequestDetailsView`                | карточка заявки (mechanic, admin)                                                                       | `ChangeStatus` (`to`, `diagnosisText`, `workDoneText`, `partsNote`, `rejectReason`), `OpenAttachment` |
| «Автомобили», `VehiclesView`        | список автомобилей (mechanic, admin), `query`, `showInactive`                                           | `Open`, `Create` (admin), `Edit`, `SetActive` (admin), `ShowQr`                  |
| `VehicleEditDialog`                 | правка (admin все поля, mechanic только `MileageKm` и `LastServiceOn`)                                  | `Save`                                                                           |
| `VehicleDetailsView`                | карточка автомобиля (mechanic, admin)                                                                   | `Edit`, `ShowQr`                                                                 |
| `VehicleQrDialog`                   | QR со ссылкой на форму для печати (mechanic, admin)                                                     | `SavePng`, `Print`                                                               |
| «Категории», `CategoriesView`       | справочник категорий (admin)                                                                            | `Create`, `Rename`, `SetActive`                                                  |
| «История», `HistoryView`            | история неисправностей (mechanic, admin), `vehicle`, `category`, `period`, `scope`, страница            | `Refresh`, `ExportCsv`                                                           |
| «Уведомления», `NotificationsView`  | свои уведомления (mechanic, admin), страница                                                            | `MarkRead`, `MarkAllRead`, `Open`                                                |
| «Аналитика», `AnalyticsView`        | показатели (mechanic, admin), `period`                                                                  | `Refresh`, `ExportCsv`                                                           |
| «Импорт», `ImportView`              | перенос заявок из таблицы и журнал переносов (mechanic, admin)                                          | `RunImport`, `Refresh`                                                           |
| «Пользователи», `UsersView`         | пользователи (admin)                                                                                    | `Create`, `Edit`, `SetActive`, `SetPassword`                                     |

Правила, которые действуют в любом проекте:

- Изменяющие команды недоступны, пока идёт предыдущая (кнопка выключена, повторный запуск игнорируется).
- Команда принимает целевое состояние (`SetActive(true)`, `ChangeStatus(to)`), а не переключает. Повторный запуск даёт тот же результат.
- Ошибка валидации: код ошибки раздела 8 показывается у поля словарным текстом, введённые значения не теряются. Ошибка хранилища или сети: сообщение в окне (`Notice`), данные формы остаются, команду можно повторить.
- Запрещённое роли действие: пункт меню и кнопка скрыты, а команда на случай обхода всё равно проверяет `Permissions.Can` и ничего не делает.
- Булев параметр фильтров принимает только значения интерфейса, значения вне белого списка (`status`, `urgency`, `period`, `scope`, `to`, `role`) в модели невозможны: списки собираются из перечислений.
- Окно блокирует ввод только на время работы с хранилищем и показывает индикатор занятости.
- Открытие ссылки из заявки идёт только через `ILauncher` и только после `SafeLink` (раздел 18).

---

## 8. Валидация

`src/Fleet.Core/Validation.cs`, `ImportRules.cs`, `SettingsRules.cs`, `Errors.cs`: чистые функции без обращения к хранилищу и сети.

```csharp
public enum ErrorCode
{
    LoginRequired, PasswordRequired, LoginFailed, LoginInvalid, LoginTaken, LoginThrottled,
    DisplayNameRequired, DisplayNameTooLong, RoleInvalid, PasswordTooShort, PasswordTooLong, LastAdmin,
    FleetNumberRequired, FleetNumberTooLong, FleetNumberTaken, PlateRequired, PlateTooLong, PlateTaken,
    MakeRequired, MakeTooLong, ModelRequired, ModelTooLong, MileageInvalid, DateInvalid,
    CategoryNameRequired, CategoryNameTooLong, CategoryTaken,
    StatusInvalid, TransitionNotAllowed, DiagnosisRequired, DiagnosisTooLong, WorkRequired, WorkTooLong,
    PartsTooLong, RejectReasonRequired, RejectReasonTooLong,
    TimestampInvalid, VehicleUnknown, VehicleInactive, CategoryUnknown, UrgencyUnknown, DescriptionRequired, LinkDropped,
    SheetHeadersInvalid, SheetUnavailable, SheetAccessDenied, DatabaseUnavailable, DatabaseAccessDenied, SchemaNewer,
    SettingsInvalid, ExportTooLarge
}
// проводной вид кода: snake_case (DescriptionRequired -> description_required)

Result<LoginInput>    Validation.Login(string? login, string? password);
Result<NewUser>       Validation.NewUser(string? login, string? displayName, Role? role);
Result<string>        Validation.Password(string? password);
Result<VehicleInput>  Validation.Vehicle(string? fleetNumber, string? plate, string? make, string? model, string? mileage, string? lastServiceOn, DateOnly todayUtc);
Result<string>        Validation.CategoryName(string? name);
Result<StatusForm>    Validation.StatusForm(RequestStatus current, RequestStatus? to, string? diagnosis, string? work, string? parts, string? reject);
Result<ImportedRequest> ImportRules.MapRow(SheetRow row, IReadOnlyDictionary<string, Vehicle> vehiclesByFoldedNumber,
                                           IReadOnlyDictionary<string, Category> categoriesByFoldedName, TimeZoneInfo sheetZone, out bool linkDropped);
string                ImportRules.ComputeKey(Instant reportedAt, string fleetNumber, string categoryName, string description, string urgencyText, string? attachmentUrl);
IReadOnlyList<SettingsIssue> SettingsRules.Validate(AppSettings settings);
```

Лимиты полей:

| поле                     | обязательное | максимум / формат                                   |
| ------------------------ | ------------ | --------------------------------------------------- |
| `login`                  | да           | `^[a-z0-9._-]{3,32}$` после `Text.Fold`             |
| `password`               | да           | от 12 до 128 кодовых точек, без обрезки пробелов    |
| `displayName`            | да           | 100 кодовых точек                                   |
| `fleetNumber`            | да           | 10 кодовых точек                                    |
| `plateNumber`            | да           | 15 кодовых точек после `NormalizePlate`             |
| `make`, `model`          | да           | 50 кодовых точек                                    |
| `mileageKm`              | нет          | целое от 0 до 9999999                               |
| `lastServiceOn`          | нет          | дата `yyyy-MM-dd`, не позже завтрашнего дня UTC    |
| `category name`          | да           | 50 кодовых точек                                    |
| `description` (из таблицы) | да         | 1000 кодовых точек, длиннее обрезается при импорте  |
| `diagnosisText`          | по статусу   | 2000 кодовых точек                                  |
| `workDoneText`           | по статусу   | 2000 кодовых точек                                  |
| `partsNote`              | нет          | 500 кодовых точек                                   |
| `rejectReason`           | по статусу   | 500 кодовых точек                                   |
| `attachmentUrl`          | нет          | до 500 символов, правила `SafeLink`                 |
| поле поиска `query`      | нет          | 100 кодовых точек, длиннее обрезается, не ошибка    |

Порядок проверок фиксирован, первая сработавшая определяет ошибку:

- `MapRow`: `timestamp_invalid`, `vehicle_unknown`, `vehicle_inactive`, `category_unknown`, `urgency_unknown`, `description_required`. Ссылка на вложение не даёт ошибки: плохая ссылка отбрасывается (`linkDropped`), заявка импортируется.
- `Vehicle`: `fleet_number_required`, `fleet_number_too_long`, `plate_required`, `plate_too_long`, `make_required`, `make_too_long`, `model_required`, `model_too_long`, `mileage_invalid`, `date_invalid`.
- `NewUser`: `login_required`, `login_invalid`, `display_name_required`, `display_name_too_long`, `role_invalid`.
- `StatusForm`: `status_invalid`, `transition_not_allowed`, затем по цели `diagnosis_required` или `work_required` или `reject_reason_required`, затем `diagnosis_too_long`, `work_too_long`, `parts_too_long`, `reject_reason_too_long`.

Правила, которые действуют в любом проекте:

- Функции возвращают код ошибки, а не текст. Тексты лежат в словаре по ключам `Error_<КодPascalCase>` (раздел 17).
- Пустое значение это `null` или строка из пробелов: обязательное поле даёт ошибку «обязательно», необязательное становится `null`.
- Длина считается в кодовых точках Unicode (`Rune`), не в `char` и не в байтах. Обрезка по лимиту не разрезает суррогатную пару.
- Переводы строк `\r\n` и `\r` заменяются на `\n` до подсчёта длины и до сохранения.
- Краевые пробелы обрезаются у логина, имён, номеров, марки, модели, названия категории; у свободного текста (`description`, `diagnosisText`, `workDoneText`, `partsNote`, `rejectReason`) сохраняются, но текст из одних пробелов считается пустым.
- Ячейка таблицы может прийти числом (`31` вместо `"31"`): `SheetParser` приводит число к строке без дробной части, `31.0` становится `"31"`.
- Максимум задан у каждого поля, неограниченных полей нет.
- Проверка атрибутами разметки (`MaxLength`) серверную проверку не заменяет.

---

## 9. Тесты

Цель: тесты ловят поломку любого критерия и любой известный класс багов. Красный тест означает ошибку в коде.

Принципы:

1. Тесты выводятся из критериев приёмки слайса, а не из готового кода. Критерии написаны в разделе 15 до того, как код написан. Тест кодирует критерий, а не повторяет реализацию.
2. Красный тест чинится правкой кода. Тест не удаляют, не ослабляют и не пропускают (`skip`, `only`, `todo`, `ignore` запрещены линтом). Если сам критерий неверен, это `CONTRACT GAP`, критерий меняет владелец.
3. Баг найден ревью, руками или в работе: сначала падающий тест с `BUG-<n>` в названии, потом правка. Тест остаётся навсегда. Пример, найденный property-тестом, добавляется строкой в таблицу случаев.
4. Запрещённый вид теста: «сохранили и проверили, что сохранилось». Такой тест зелёный и на сломанной валидации. На каждый критерий с отказом есть тест на отказ.
5. Трассировка. ID критерия строится из метки слайса в заголовке раздела 15 и номера пункта в списке критериев: `S1.2`, `S0A.5`, `SL.3`. ID входит в название теста: метод `S4_6_RejectsMissingDiagnosisAndWritesNothing` или `[Fact(DisplayName = "S4.6: rejects missing diagnosis and writes nothing")]`. Допустима запись `S1.2`, `S1_2` или `s1_2` (идентификаторы C# не допускают точку). `criteria` ищет без учёта регистра и разделителя и падает, если у критерия нет теста в `tests/` или `e2e/`. Пометка стоит в конце пункта: `(ручной)` означает проверку человеком, `(CI: job)` означает проверку job'ом CI с названием в скобках.
6. Названия тестов, переменные и комментарии в тестах английские (раздел 11).

Уровни:

| уровень     | где                   | что проверяет                                                        | запуск          |
| ----------- | --------------------- | -------------------------------------------------------------------- | --------------- |
| unit        | `tests/`              | чистая логика: валидация, разбор строк таблицы, правила статусов, `SafeLink` | `gate`  |
| integration | `tests/`              | модели представления, модуль данных на изолированной схеме, скрипты  | `gate`          |
| property    | `tests/`              | инварианты на случайных входах                                       | `gate`          |
| e2e         | `e2e/`                | собранное приложение: сценарии окон, клавиатура, доступность (UIA)   | CI, `gate-full` |
| load        | `e2e/` или `scripts/` | бюджет производительности и параллелизм (слайс E)                    | CI              |
| mutation    | `mut`                 | качество тестов чистых модулей                                       | CI на PR        |

Изоляция:

- Хранилище в тестах это отдельная схема PostgreSQL на каждый тест: сервер задаёт `FLEET_TEST_DB`, хелпер создаёт схему со случайным именем, применяет миграции, после теста удаляет схему. Рабочая база и реальные настройки тесты не трогают. Файл настроек тесты создают во временном каталоге и передают через `FLEET_SETTINGS_PATH`. Сеть и Google в тестах не используются: источник строк подменяет `FakeSheetSource`, время `FakeClock`, окна `FakeDialogs`.
- Модели представления вызываются напрямую с подставленными зависимостями (`IClock`, `ISheetSource`, `IDialogs`, `IFileSaver`, `ILauncher`), без окон. Хелперы `tests/Fleet.Tests/Helpers` проверяют результат отказа и ошибки.
- Время, случайные числа и сеть подменяются или не используются. Порядок тестов не влияет на результат.

Инварианты для property-тестов:

- `SafeLink.TryNormalize(x)` для любой строки не падает, а при успехе возвращает адрес `https` с хостом `drive.google.com` или `docs.google.com`.
- `Text.Fold` идемпотентна, `NormalizePlate(NormalizePlate(x)) == NormalizePlate(x)`, `NaturalCompare` антисимметрична и транзитивна на случайных строках.
- `StatusRules`: из `closed` и `rejected` нет допустимых переходов, любое допустимое состояние достижимо из `new`.
- `ImportRules.ComputeKey` детерминирован и не зависит от номера строки; `MapRow` не падает на любых значениях ячеек.
- `Validation.*`: при успехе обязательные поля непустые, обрезаны, не длиннее лимита в кодовых точках, свободный текст без `\r`. При ошибке нарушено то правило, которое названо в коде ошибки.
- `Text.PreviewLine(text, max)` и подобные форматтеры: длина результата не больше `max` кодовых точек, без перевода строки.

Покрытие:

- Задача `cov` входит в `gate`. Пороги: 100% строк, ветвей и функций для чистых модулей (проект `Fleet.Core`); не меньше 90% для остального кода кроме `Fleet.App`. Разметку и код окон покрывает e2e.
- Строка без покрытия допускается только с пометкой инструмента и комментарием с причиной. Ревью проверяет каждый такой случай.
- Покрытие показывает, что строка выполнялась, а не что поведение проверено. Поведение проверяют трассировка критериев и мутации.

Мутации:

- `mut` мутирует чистые модули. Порог 80%. Выживший мутант означает слабый тест: допиши тест, порог не снижай.

Словари и локализация:

- Тесты словаря: у каждого значения `MessageKey` есть непустая строка, у каждого `ErrorCode` есть ключ `Error_<КодPascalCase>`, плейсхолдеры согласованы, ключи из XAML существуют, литералов с кириллицей вне `I18n/Messages.ru.cs` и `Core/SheetHeaders.cs` нет. Продукт одноязычный, паритета языков нет.

E2E:

- Собранный артефакт запускается дважды: основной экземпляр и экземпляр с пустым хранилищем. Файлы `empty.*` читают пустой экземпляр и ничего не пишут. Остальные сценарии создают свои данные с уникальными именами и не рассчитывают на пустое состояние.
- UI-тесты ищут элементы по `AutomationId` и имени, не по координатам и не по тексту, который может измениться.
- Приложение стартует с явным `FLEET_SETTINGS_PATH` во временном каталоге и отдельной схемой базы. Источник таблицы в UI-тестах подменяется встроенным тестовым источником, включаемым настройкой теста, настоящий Google не вызывается.

---

## 10. Проверки и гейт

Задачи из таблицы раздела 2.

- `gate` = `fmt`, `lint`, `types`, `docs`, `criteria`, `cov`. До слайса 0B `gate` = `fmt`, `lint`, `types`, `test`.
- `gate-full` = `gate`, `build`, `e2e`.
- В CI дополнительно идут `audit`, `secrets`, `mut`.

`gate` красный: слайс не закрыт. Правки по гейту делаются в том же заходе. Слайс закрывает зелёный CI (раздел 20).

Что ловит каждая задача:

- `fmt`: расхождения форматирования, включая документы;
- `lint`: мёртвый код, небезопасные конструкции (раздел 18), `skip` и `only` в тестах, `TODO`, `FIXME` и заглушки («не реализовано»);
- `types`: типы, компиляция без запуска, предупреждения о доступности как ошибки; на чистой копии репозитория задача сама выполняет `restore`, иначе падает;
- `docs`: заполнены ли плейсхолдеры, на месте ли документы и переводы, актуальны ли они (раздел 17);
- `criteria`: у каждого критерия приёмки есть тест (раздел 9);
- `cov`: тесты критериев и пороги покрытия;
- `e2e`: поведение собранного приложения, окна, клавиатура, доступность;
- `mut`: тесты чистых модулей замечают порчу кода;
- `audit`, `secrets`: уязвимые зависимости и секреты.

Git-хуки (задача `hooks`):

| хук        | что запускает                       |
| ---------- | ----------------------------------- |
| pre-commit | `fmt` и `lint` на изменённых файлах |
| commit-msg | `commit` по формату раздела 11      |
| pre-push   | `gate`                              |

Хуки дают быструю обратную связь. Обязательный барьер это CI: пропуск хуков (`--no-verify`) его не обходит.

---

## 11. Конвенция текста

Код, комментарии, коммиты, названия тестов, сообщения в консоль и журнал: по-английски. Тексты интерфейса лежат только в словарях (раздел 17). Литералов с буквами алфавитов, отличных от латиницы, вне словарей нет, тест это проверяет.

`tech.md` написан на языке исходника из таблицы параметров. Публичные документы пишутся по-английски.

Коммиты, Conventional Commits, фиксированный формат:

```
type(scope): summary
```

- `type` из набора `feat|fix|test|refactor|chore|docs`;
- `scope`: строчные латинские буквы, цифры и дефис;
- `summary` в императиве, со строчной буквы, без точки, до 50 символов;
- тело только чтобы объяснить _почему_, не _что_;
- коммитить по ходу работы маленькими шагами, не одним коммитом в конце. Каждый коммит по возможности проходит `types`.

Примеры: `feat(requests): add status filter to list`, `test(import): cover empty description case`. Служебные коммиты `Merge ...` и `Revert "..."` формат не проверяет.

Правила письма для всей прозы проекта (коммиты, комментарии, README): активный залог, конкретика вместо общих фраз, без вводных оборотов, без длинного тире, без наречий-усилителей. Комментарий объясняет причину решения, а не пересказывает соседнюю строку. Закомментированный код не оставлять.

Перед написанием README посмотри [https://docs.github.com/en](https://docs.github.com/en), [https://github.com/matiassingers/awesome-readme](https://github.com/matiassingers/awesome-readme), [https://www.makeareadme.com/](https://www.makeareadme.com/)

---

## 12. Definition of Done

### Одного слайса

1. Критерии приёмки слайса из раздела 15 выполнены. Окна и сценарии проверены руками в запущенном приложении, в том числе клавиатурой.
2. Тесты написаны из критериев, `gate` зелёный, `criteria` не называет ни одного критерия без теста.
3. Окна и состояния слайса добавлены в список `e2e` проверки доступности (UIA), нарушений нет.
4. Каждая новая видимая строка есть в словаре `ru`. Продукт одноязычный.
5. Новых файлов, абстракций и зависимостей сверх описанных в этом файле нет.
6. Мёртвого кода, заглушек, `TODO` и `FIXME` нет: неиспользуемые экспорты, компоненты, стили, ключи словаря.
7. Ревью по разделу 16 проведено отдельным заходом, блокирующие находки исправлены, остальные переданы владельцу.
8. Коммиты по конвенции раздела 11.
9. CI зелёный на ветке слайса.
10. `tech.md` не изменён (изменение контракта идёт отдельно, через раздел 13).

### Всего продукта

Продукт принят, когда закрыты все слайсы раздела 15 и выполнены критерии слайса R: функции из раздела 1 работают, нефункциональные требования подтверждены замерами, обновление с предыдущего релиза и восстановление из резервной копии проверены, модель угроз раздела 18 пройдена, документы и переводы полные и вычитаны, релиз-кандидат отработал срок прогона без блокирующих дефектов.

---

## 13. CONTRACT GAP

Не хватает поля, типа, функции, окна, команды или файла: работа останавливается. Выдай блок и жди ответа:

```
CONTRACT GAP
Что нужно: <поле/тип/функция>
Зачем: <какой критерий приёмки без него не выполняется>
Предлагаемая форма: <точная сигнатура или колонка с типом>
Что делаю пока: <заглушка локально в своём слайсе / жду>
```

Код с выдуманным типом не пиши. Схему данных, тип сущности, API модуля данных, список примитивов сам не расширяй.

К контракту относятся также: список языков, имена полей файла настроек и переменных окружения, имена задач, формат шапки перевода, режим `Локализация`, дерево папок из раздела 3, список зависимостей из раздела 2, нефункциональные требования из раздела 1. Новый ключ словаря контрактом не считается: слайс добавляет ключи сам, в словарь языка по умолчанию.

---

## 14. Правила поведения в сессии

- Думай до кода: назови допущения, спроси при неоднозначности, покажи варианты вместо молчаливого выбора.
- Простота: никаких фич сверх запрошенного, никаких абстракций под одноразовый код, никакой обработки ошибок, которых не бывает. Реальные эксплуатационные сбои (нет места на диске, хранилище заблокировано или повреждено, порт занят) входят в слайс E и обрабатываются там по его критериям.
- Хирургические правки: соседний рабочий код не улучшать и не рефакторить. Каждая изменённая строка следует из текущей задачи.
- Один слайс за заход. Не выкатывай всё приложение сразу.
- Ревью идёт вторым заходом в новом контексте, после того как слайс готов, а не в том же сообщении, где написан код.
- Красный тест означает ошибку в коде. Тест не удаляй, не ослабляй, не пропускай. Тест противоречит критерию: `CONTRACT GAP`.
- Читаешь только `tech.md`, переводы игнорируешь.
- Видимый текст пишешь в словарь `ru`. Продукт одноязычный, переводы касаются только документов (слайс L).
- Готовый продукт не оставляет за собой заглушек: `TODO`, `FIXME`, временные обходы и закомментированный код в слайс не попадают.

---

## 15. Стадии и слайсы

Порядок жёсткий, сверху вниз. Один слайс за один заход сессии. Слайс закрыт, когда выполнен Definition of Done из раздела 12. Слайс вертикальный: от хранилища до окна. Половина слайса не закрывается.

Продукт готовый, поэтому в плане нет «временных» слайсов: каждая функция из раздела 1 доводится до конца в своём слайсе, а то, что делает продукт эксплуатируемым, имеет собственные слайсы E, D, L, R.

Стадии:

1. **Каркас.** Слайсы 0A и 0B. Фичи не начинаются, пока критерии каркаса не зелёные.
2. **Ядро.** Слайсы 1 (вход и роли), 2 (справочники), 3 (импорт из таблицы), 4 (обработка заявок механиком).
3. **Остальные функции.** Слайсы 5 (карточка и история), 6 (уведомления), 7 (аналитика и экспорт).
4. **Эксплуатационная готовность.** Слайс E.
5. **Документация.** Слайс D (на английском).
6. **Локализация.** Слайс L (перевод документов на русский, вычитка).
7. **Релиз и приёмка.** Слайс R.

Идентификаторы критериев. Заголовок слайса `### Слайс <метка>: название`, метка из цифр и заглавных латинских букв (`0A`, `3`, `E`). ID критерия: `S<метка>.<номер пункта>`.

Формат слайса: **Файлы**, **Что делает**, **Критерии приёмки** (нумерованный список), **Тесты** (файл → критерии, таблицы граничных случаев), **Не делать**. В конце пункта критерия может стоять пометка `(ручной)` или `(CI: job)`.

---

### Слайс 0A: каркас приложения

**Что собрать:**

- Решение и проекты по разделу 3, `global.json` с версией SDK .NET 10, `Directory.Build.props`, `Directory.Packages.props`, зависимости из раздела 2, задачи `fmt`, `fmt-write`, `lint`, `types`, `test`, `build`, `gate` в `justfile`.
- Типы приложения (`Types.cs`, `Errors.cs`), модуль данных (`Entities.cs`, `FleetDbContext.cs`, миграция `Initial`, `Mapper.cs`, `FleetStore.cs` по разделу 5), валидация (раздел 8, без импорта), `Text.cs`, `Format.cs`, `SafeLink.cs`, `SettingsRules.cs`, `Permissions.cs`.
- Словарь `ru` (`I18n/*`) и `Translator`, `Services.cs` (интерфейсы), `ViewModelBase`.
- Приложение запускается: `Fleet.App.csproj`, `App.xaml`, пустое `MainWindow`, `Styles/Theme.xaml`, общие элементы управления (раздел 6), `JsonSettingsStore` и `DpapiProtector`, `LogSetup` (файловый журнал JSON).
- Правила анализаторов раздела 18 (`.editorconfig`, `BannedSymbols.txt`), запрет `skip` в тестах (`xUnit1004`); запрет `TODO`, `FIXME`, заглушек добавляет слайс 0B (`forbidden`).
- `tests/Fleet.Tests/Helpers`, `Seed.cs` (категории по умолчанию, названия берутся из ключей `Seed_Category_*` словаря), `.gitignore`.

**Критерии приёмки:**

1. `gate` зелёный на пустом проекте. (CI: gate)
2. Приложение запускается и показывает главное окно с заголовком. (ручной)
3. Миграции: пустая БД получает схему и версию 1. БД с прежними миграциями обновляется без потери данных (тест на фикстуре, пока миграция одна: повторное открытие ничего не меняет). БД новее приложения не открывается, ошибка называет неизвестную миграцию.
4. Маппер: статусы, срочность, роли, виды уведомлений переводятся в перечисления и обратно, неизвестное значение даёт исключение с названием поля, время приходит как `Instant` с нулевым смещением и записывается ISO 8601 с `Z`, момент совпадает с БД.
5. API данных: отсутствующая сущность даёт `null` или `NotFound` без исключения, изменение несуществующей ничего не создаёт, повтор флага не падает, метасимволы запросов (`'`, `;`, `%`, `_`, `\`) сохраняются и ищутся буквально, конфликт уникальности возвращается как `Conflict` с кодом.
6. `Validation` выполняет все правила раздела 8 на таблице случаев: пустое, пробельное, `null`, граница лимита и лимит плюс один, кодовые точки против единиц UTF-16 (эмодзи), `\r\n`, порядок ошибок.
7. Словарь: у каждого значения `MessageKey` есть непустая строка, у каждого `ErrorCode` есть ключ `Error_<КодPascalCase>`, плейсхолдеры согласованы, каждый ключ, на который ссылается XAML (`Texts[Имя]`), есть в `MessageKey`, вне `I18n/Messages.ru.cs` и `Core/SheetHeaders.cs` нет литералов с кириллицей в `src/` (проверяются `.cs` и `.xaml`).
8. Анализаторы: небезопасные конструкции раздела 18 (`FromSqlRaw`, `ExecuteSqlRaw`, `Process.Start` со строкой, `[Fact(Skip=...)]`) дают ошибку компиляции или `lint` (тест компилирует фикстуры Roslyn-ом).
9. `Seed`: на пустой таблице категорий добавляет 7 категорий по умолчанию, повторный запуск и запуск на непустой таблице ничего не пишет.
10. `Text`: `Fold` идемпотентна и равна для NFC и NFD записи, не зависит от локали процесса (тест под `tr-TR`); `NormalizePlate` убирает пробелы и приводит регистр; `NaturalCompare` сравнивает числа в строках по значению (`9` перед `31`); `PreviewLine` не длиннее лимита в кодовых точках и без перевода строки.
11. `Format`: `FormatInstant(instant, zone)` даёт `dd.MM.yyyy HH:mm` в заданном поясе, `FormatDuration` даёт дни и часы без сдвигов пояса; тест с поясом без перехода и с переходом на летнее время.
12. `SafeLink` выполняет таблицу раздела 18: допустимые `https://drive.google.com/...` и `https://docs.google.com/...`, а `http://`, `javascript:`, `file:`, `https://evil.example`, `https://drive.google.com.evil.example`, адрес с логином и паролем, управляющие символы, 501 символ, пустая строка и `null` отклоняются.
13. `SettingsRules.Validate` проверяет каждое поле раздела 2 на таблице случаев (пусто, граница, неизвестный часовой пояс, шаблон без `{fleetNumber}`, шаблон не `https`, `autoMinutes` вне `0` и `1..1440`), возвращает все ошибки сразу, у каждой код `settings_invalid` и название поля.
14. Пароль базы хранится в файле настроек только как блоб DPAPI (`CurrentUser`), открытого текста нет в файле; сохранение и чтение возвращают тот же пароль. (CI: e2e)

**Тесты:** `DbTests` (3), `MapperTests` (4), `StoreTests` (5), `ValidationTests` (6), `I18nTests` (7), `LintRulesTests` (8), `SeedTests` (9), `TextTests` (10), `FormatTests` (11), `SafeLinkTests` (12), `SettingsRulesTests` (13), `e2e/Fleet.UiTests/SettingsProtectionTests.cs` (14). Таблицы граничных случаев пишутся в самом тесте.

**Не делать:** функции продукта, вход и первый запуск (слайс 1), перенос заявок (слайс 3), сбои хранилища и сети (слайс E).

---

### Слайс 0B: инфраструктура проверок

**Что собрать:**

- `scripts/Fleet.Checks`: команды `check-criteria`, `check-docs`, `check-commit-msg`, `coverage`, `forbidden`. Каждая это чистая функция плюс запуск командой с кодом выхода 1 при ошибке.
- Задачи `cov`, `docs`, `criteria`, `commit`, `e2e`, `gate-full`, `mut`, `audit`, `secrets`, `hooks`; задача `lint` получает вторую команду `forbidden`; `gate` получает `docs`, `criteria`, `cov` вместо `test`.
- Конфиги: пороги покрытия, `stryker-config.json`, `lefthook.yml`.
- UI-тесты: `Harness/AppHost.cs` (запуск `Fleet.exe` с отдельным файлом настроек и схемой базы, поиск окон), smoke и доступность.
- Файлы CI и обновления зависимостей по разделу 20.

**Критерии приёмки:**

1. `criteria` читает раздел 15, строит ID по правилу раздела 9, сообщает ID без теста и завершается кодом 1. Критерии с пометками «ручной» и «CI» в конце пункта пропускаются.
2. `docs` читает режим из строки `Локализация` в шапке `tech.md`. Значение кроме `отложена` и `включена` даёт ошибку. Во всех режимах `docs` завершается кодом 1, если в `tech.md` остались незаполненные плейсхолдеры (двойная открывающая фигурная скобка) или строка-маркер шаблона. В режиме `включена` код 1 дают также для документов с переводом: отсутствующий перевод, устаревший хеш в шапке, различие структуры заголовков, различие числа блоков кода.
3. `commit` принимает `feat(requests): add status filter` и `Merge branch 'x'`. Отклоняет: неизвестный `type`, отсутствующий `scope`, заглавную первую букву, точку в конце, summary из 51 символа, пустую строку.
4. Пороги покрытия настроены (`coverage` падает при 99% строк в `Fleet.Core`), `mut` проходит с порогом 80%. (CI: mutation)
5. Собранное приложение (`build`) запускается из каталога `artifacts/app` с отдельным файлом настроек, главное окно или окно первого запуска находится средствами UI Automation за 10 секунд, процесс завершается кодом 0 после закрытия окна. (CI: e2e)
6. Хуки блокируют коммит с плохим сообщением и push с красным гейтом. (ручной)
7. CI запускается на pull request и push в основную ветку и содержит job'ы раздела 20. (CI: gate)
8. `docs` зелёный для `tech.md`. (CI: gate)

**Тесты:** `CriteriaCheckTests` → 1; `DocsCheckTests` → 2, 8 (отдельный случай на каждое условие критерия 2 и на нормализацию `\r\n` перед хешем); `CommitMsgCheckTests` → 3; `CoverageCheckTests` → 4; `ForbiddenCheckTests` (поведение задачи `lint`); `e2e/Fleet.UiTests/SmokeTests.cs` → 5. Таблицы случаев пишутся в самих тестах. Критерии 6 и 7 проверяют вручную и CI.

**Не делать:** проверку документов проекта (они появятся в слайсе D), установщик, матрицу версий Windows.

---

Каталог типовых критериев. Перед закрытием слайса пройди список и добавь в слайс критерий для каждого применимого пункта. Применимо и не добавлено: слайс не готов.

- Ввод в окно: пустое, из одних пробелов, ровно лимит, лимит плюс один, символы вне базовой плоскости Unicode, многострочное значение; результат ошибки показывается у поля, введённое сохраняется.
- Сущности и идентификаторы: сущность, удалённая или изменённая другим клиентом, даёт понятное сообщение и обновление данных, а не падение; повтор действия даёт тот же результат.
- Состояние и повторы: команда принимает целевое состояние, повторная команда ничего не меняет, команда блокируется на время выполнения.
- Списки и поиск: порядок задан и проверен, пагинация на границах (пусто, ровно страница, страница плюс одна), пустой список и пустой результат поиска имеют разные тексты, поиск не зависит от регистра, NFC и NFD, спецсимволы буквальны, запрос в 10000 символов не падает.
- Права: проверка `Permissions` для каждой команды слайса по обеим ролям, скрытые пункты меню не обходятся.
- Данные из таблицы и от пользователя выводятся как текст, длинные значения не ломают окно (перенос слов или обрезка с подсказкой).
- Окна: заголовок окна, один `PageTitle`, `AutomationProperties.Name` у каждого интерактивного элемента, порядок Tab, Enter и Esc по правилам, окно работает при масштабе 200% и размере 1280 на 720 без потери содержимого, состояние не передаётся только цветом.
- Сбои: недоступная база и сеть дают сообщение и возможность повторить, данные формы не теряются, приложение не падает.

---

### Слайс 1: вход, пользователи, настройки

**Файлы:** `Core/LoginThrottle.cs`, `Presentation/Passwords.cs`, `Session.cs`, `ViewModels/Login`, `FirstRun`, `Settings`, `Shell`, `Users`, `UserEdit`, окна `LoginWindow`, `FirstRunWindow`, `SettingsWindow`, `MainWindow`, `UsersView`, `UserEditDialog`, `App.xaml.cs` (запуск), пользователи в `FleetStore.cs`.

**Что делает:**

- Запуск: читается файл настроек. Если настроек нет или они не проходят `SettingsRules`, открывается `SettingsWindow` (при первом запуске его может заполнить любой, потом только admin). Дальше подключение к базе и миграции. Если в базе нет пользователей, открывается `FirstRunWindow` для создания первого администратора. Иначе `LoginWindow`.
- `SettingsWindow`: поля раздела 2, кнопки `TestDatabase` (подключение и проверка версии схемы) и `TestSheet` (чтение первой строки таблицы и проверка заголовков, работает после слайса 3). Сохранение пишет файл, пароль базы шифруется DPAPI. Окно показывает все ошибки `SettingsRules` сразу.
- Вход: логин проходит `Text.Fold`, пароль проверяется argon2id. На неизвестный логин проверка идёт против фиктивного хеша. Успех сохраняет пользователя в `Session` и открывает `MainWindow`. `SignOut` очищает `Session`, закрывает окна и возвращает `LoginWindow`.
- `LoginThrottle`: 5 неудач за 15 минут на один логин блокируют вход на 15 минут (`login_throttled`). Хранится в памяти процесса, время подставляется.
- Администратор управляет пользователями (`UsersView`): создание, правка имени и роли, флаг активности, новый пароль. Систему нельзя оставить без активного `admin`: ответ `last_admin`.
- `Permissions` проверяет матрицу раздела 4 в каждой команде. `MainWindow` показывает только доступные роли разделы меню.
- Журнал аудита (файл журнала): события `login.ok`, `login.failed`, `logout`, `user.created`, `user.updated`, `user.active`, `user.password`, `settings.saved` с `user_id` (если известен) и временем UTC, без пароля и без введённого логина.

**Критерии приёмки:**

1. Верный логин и пароль открывают главное окно, `Session` содержит пользователя, меню соответствует роли.
2. Неверный логин, неверный пароль и неактивный пользователь дают одинаковый результат: `login_failed`, тот же текст, вход не выполнен.
3. Пустой логин или пароль: `login_required` или `password_required`, поле логина сохраняет введённое, пароль в окне очищается.
4. Троттлинг: 5 неудач подряд, шестая попытка с верным паролем даёт `login_throttled`; через 15 минут (подменённые часы) вход проходит; другой логин не затронут.
5. Выход очищает `Session`, закрывает все окна кроме входа, возврат назад невозможен.
6. Первый запуск: при пустой таблице пользователей открывается `FirstRunWindow`, создание администратора проходит валидацию (раздел 8) и открывает вход; при непустой таблице окно не открывается.
7. Пароль хранится как argon2id (раздел 18), короче 12 и длиннее 128 кодовых точек отклоняется (`password_too_short`, `password_too_long`), верификация работает на хешах разных параметров.
8. Администратор создаёт, правит, деактивирует пользователей; логин уникален после `Fold` (`login_taken`); деактивация и понижение последнего активного `admin` дают `last_admin`, состояние не меняется; формат логина по разделу 8; деактивированный пользователь не входит.
9. Матрица прав: таблица `Permissions.Can` по всем действиям раздела 4 и двум ролям; модель представления вызывает проверку в каждой команде слайсов (тест вызывает команды с ролью без права, результат: ничего не меняется).
10. Настройки: `SettingsWindow` показывает все ошибки `SettingsRules` одновременно, `TestDatabase` различает «сервер недоступен» (`database_unavailable`), «неверный пароль или нет доступа» (`database_access_denied`), «база новее приложения» (`schema_newer`) разными сообщениями, `Save` не пишет файл при ошибках, файл не содержит открытого пароля.
11. Запуск без настроек и с повреждённым файлом настроек открывает `SettingsWindow`, не падает, повреждённый файл сохраняется с суффиксом `.bad` и не перезаписывается молча.
12. Журнал аудита содержит перечисленные события с `user_id` и без пароля и введённого логина; тест подаёт «секретное» значение и ищет его в журнале.
13. Окна `LoginWindow`, `FirstRunWindow`, `SettingsWindow`, `UsersView`, `UserEditDialog` проходят проверку UIA (имена элементов, порядок Tab, Enter и Esc), ошибки связаны с полями.

**Тесты:** `LoginTests` → 1-6, 12; `LoginThrottleTests` → 4; `PasswordsTests` → 7; `UsersTests` → 8; `PermissionsTests` → 9; `SettingsTests` → 10, 11; `e2e/Fleet.UiTests/FirstRunTests.cs` → 6, `AccessibilityTests.cs` и `KeyboardTests.cs` → 13. Таблицы: логины и пароли на границах.

**Не делать:** восстановление пароля, двухфакторную аутентификацию, внешние провайдеры входа, «запомнить меня», блокировку приложения по простою.

---

### Слайс 2: справочники, автомобили и категории

**Файлы:** `Core/FormLink.cs`, `ViewModels/Vehicles`, `VehicleEdit`, `VehicleQr`, `Categories`, окна `VehiclesView`, `VehicleEditDialog`, `VehicleQrDialog`, `CategoriesView`, автомобили и категории в `FleetStore.cs`.

**Что делает:**

- `VehiclesView`: список автомобилей, порядок по `FleetNumber` через `Text.NaturalCompare`, поиск `query`, по умолчанию только активные, флажок «показать неактивные».
- Создание автомобиля (admin): валидация по разделу 8. Правка (admin): все поля. Правка (mechanic): только `MileageKm` и `LastServiceOn`, остальные поля недоступны и не отправляются.
- Деактивация и возврат: `SetActive(false)` и `SetActive(true)` с подтверждением через `ConfirmDialog`.
- `VehicleQrDialog`: QR-код с адресом формы `FormLink.Build(form.urlTemplate, fleetNumber)`, подпись (номер, госномер, марка, модель). Действия: сохранить PNG (`IFileSaver`) и печать.
- `FormLink.Build`: подставляет номер автомобиля вместо `{fleetNumber}`, номер проходит процентное кодирование URL (`Uri.EscapeDataString`).
- `CategoriesView` (admin): список, создание, переименование, флаг активности. Неактивные категории остаются у старых заявок и принимаются импортом.

**Критерии приёмки:**

1. Список автомобилей: порядок по `NaturalCompare` (`9`, `31`, `31А`), пустой список и пустой результат поиска имеют разный текст.
2. Поиск `query` по номеру, госномеру, марке, модели: регистр, NFC и NFD, кириллица и латиница, спецсимволы поиска буквальны, запрос в 10000 символов не падает (обрезается до 100).
3. Создание автомобиля администратором: валидные поля создают запись, список обновляется, окно закрывается.
4. Уникальность: повторный `FleetNumber` (после `Fold`) даёт `fleet_number_taken`, повторный госномер после `NormalizePlate` (`а 412 вк 142` и `А412ВК142`) даёт `plate_taken`, ничего не записано, введённое сохранено.
5. Границы полей: `FleetNumber` 10 и 11, госномер 15 и 16, марка и модель 50 и 51 кодовая точка, пробег `-1`, `0`, `9999999`, `10000000`, `abc`, дата дальше завтрашнего дня, пустые обязательные: коды раздела 8, на лимите проходит, на единицу больше отклоняется.
6. Механик правит только `MileageKm` и `LastServiceOn`: команда с другими полями не меняет их, посторонние автомобили не затронуты.
7. Деактивация принимает целевое состояние: повтор `SetActive(false)` даёт тот же результат, неактивный автомобиль не в списке по умолчанию, флажок «показать неактивные» его показывает; отказ в `ConfirmDialog` ничего не меняет.
8. `FormLink.Build` на таблице случаев: номер с пробелом, `&`, `=`, `#`, кириллицей и эмодзи кодируется, шаблон без `{fleetNumber}` даёт ошибку, результат остаётся `https`.
9. Диалог QR: PNG не пуст, размер не меньше 300 на 300, содержимое QR равно `FormLink.Build`, подпись содержит номер, госномер, марку, модель; сохранение и печать доступны `mechanic` и `admin`; отмена выбора файла ничего не пишет.
10. Категории: администратор создаёт, переименовывает, деактивирует; имя уникально после `Fold` (`category_taken`), пустое даёт `category_name_required`, 51 кодовая точка даёт `category_name_too_long`, на лимите проходит.
11. Права: `mechanic` не создаёт автомобиль и не открывает «Категории» (пункта меню нет, команда ничего не делает), `admin` и `mechanic` открывают список и диалог QR.
12. Окна `VehiclesView`, `VehicleEditDialog`, `VehicleQrDialog`, `CategoriesView` проходят проверку UIA, при масштабе 200% нет потери содержимого. (ручной)

**Тесты:** `VehiclesTests` → 1-7, 9, 11; `FormLinkTests` → 8; `CategoriesTests` → 10, 11; `StoreTests` (дополнения) → 4; `TextTests` (дополнения) → 1, 2; `e2e/Fleet.UiTests/AdminFlowTests.cs` → 3, 9 (окно QR открывается), `AccessibilityTests.cs` (дополнения).

**Не делать:** иерархию категорий, массовый импорт автомобилей, фото автомобилей, привязку водителя к автомобилю, изменение самой Google Формы.

---

### Слайс 3: импорт заявок из Google Таблицы

**Файлы:** `Core/ImportRules.cs`, `SheetHeaders.cs`, `Sheets/ISheetSource.cs`, `SheetParser.cs`, `GoogleSheetSource.cs`, `ImportService.cs`, `Presentation/Jobs/ImportJob.cs`, `ViewModels/Import`, окно `ImportView`, `InsertImported`, `RecordImportRun`, `ListImportRuns` в `FleetStore.cs`.

**Что делает:**

- `GoogleSheetSource` читает лист `sheet.tabName` через Google Sheets API (`spreadsheets.values.get`, диапазон всего листа, `valueRenderOption=UNFORMATTED_VALUE`, `dateTimeRenderOption=SERIAL_NUMBER`) от сервисного аккаунта из `sheet.serviceAccountKeyPath`, права только на чтение (`spreadsheets.readonly`).
- `SheetParser`: первая строка это заголовки. Столбцы находятся по названиям из `sheet.headers` (сравнение через `Fold`, лишние столбцы игнорируются, порядок любой). Нет обязательного заголовка (`timestamp`, `vehicle`, `category`, `description`, `urgency`; `attachment` необязателен): ошибка запуска `sheet_headers_invalid`. Остальные строки превращаются в `SheetRow`, полностью пустые строки пропускаются. Число в ячейке превращается в строку без дробной части.
- `ImportRules.MapRow` превращает `SheetRow` в `ImportedRequest`: время (числовая дата Google Таблиц, дни от 30.12.1899, дробная часть это время суток) считается местным временем пояса `sheet.timeZone` и переводится в UTC; автомобиль ищется по `Fold(FleetNumber)`; категория по `Fold(Name)`; срочность по значениям `SheetHeaders.UrgencyValues` («Низкая», «Средняя», «Высокая»); описание обрезается до 1000 кодовых точек; вложение проходит `SafeLink`.
- `ImportKey` это hex SHA-256 от строки `<ReportedAt в ISO 8601 UTC>|<FleetNumber после Fold>|<название категории после Fold>|<описание после нормализации перевода строк>|<текст срочности после Fold>|<ссылка или пусто>`. Номер строки в ключ не входит: сдвиг строк в таблице не создаёт дублей.
- `ImportService.Run(userId, now)`: читает таблицу, загружает автомобили и категории (включая неактивные), мапит строки, вызывает `InsertImported` для успешных, пишет `ImportRun`. Строки с ошибкой в базу не попадают и пробуются заново при каждом следующем запуске, пока источник не исправлен. Строки с ошибкой перечисляются в журнале запуска (`<номер строки>:<код>`).
- `InsertImported`: в одной транзакции под `pg_advisory_xact_lock` пропускает строки с известным `ImportKey`, создаёт `Request` со статусом `new` (`CreatedAt` = `ReportedAt`, `ImportedAt` = `now`, `UpdatedAt` = `now`), запись `StatusChange` (из `null` в `new`, `At` = `ReportedAt`, `UserId` `null`). Уведомления по новым заявкам создаёт слайс 6.
- `ImportJob` запускает `ImportService.Run` каждые `import.autoMinutes` минут, пока открыто главное окно. `0` отключает таймер. Запуски не накладываются: если предыдущий не закончился, новый пропускается.
- `ImportView`: кнопка «Обновить из таблицы» (`RunImport`), итог последнего запуска (прочитано, загружено, пропущено, с ошибкой), строки ошибок словарным текстом, журнал последних 50 запусков.
- Права: запускать импорт могут `mechanic` и `admin`.

**Критерии приёмки:**

1. `SheetParser`: заголовки находятся по названиям независимо от порядка столбцов, регистра и пробелов по краям, лишние столбцы игнорируются, нет обязательного заголовка даёт `sheet_headers_invalid` и не создаёт заявок, пустые строки пропускаются, число `31` и `31.0` становится `"31"`.
2. Время: таблица случаев для `MapRow`: целое число (полночь), дробная часть (полдень, секунды), граница суток, пояс без перехода и пояс с переходом на летнее время, значение `null`, текст, отрицательное число, `NaN` дают `timestamp_invalid`.
3. Автомобиль: поиск по `Fold(FleetNumber)` (NFC и NFD, регистр, пробелы по краям, число из ячейки), неизвестный номер даёт `vehicle_unknown`, неактивный автомобиль даёт `vehicle_inactive`.
4. Категория: поиск по `Fold(Name)`, неизвестная даёт `category_unknown`, неактивная категория принимается.
5. Срочность: три значения из `SheetHeaders.UrgencyValues` (регистр и пробелы по краям не важны) дают `low`, `medium`, `high`, пустое и неизвестное дают `urgency_unknown`.
6. Описание: пустое и из пробелов даёт `description_required`; ровно 1000 кодовых точек проходит, 1001 обрезается до 1000 без разрезания суррогатной пары; `\r\n` становится `\n`.
7. Вложение: `SafeLink` допустимая ссылка сохраняется, недопустимая отбрасывается, заявка загружается без ссылки, в журнале запуска появляется `<строка>:link_dropped`.
8. `ImportKey` детерминирован: одна и та же строка даёт один ключ; изменение времени, автомобиля, категории, описания, срочности или ссылки меняет ключ; номер строки и регистр букв номера на ключ не влияют.
9. `InsertImported`: создаёт заявки со статусом `new`, `CreatedAt` равен времени отправки формы, `ImportedAt` равен `now`, журнал статусов содержит запись из `null` в `new` с `At` = `ReportedAt`; повторный вызов с теми же строками создаёт 0 заявок и возвращает `Skipped` = число строк; сбой в середине (подмена) откатывает весь пакет, повторный вызов загружает его целиком.
10. Параллелизм: два одновременных запуска импорта с одними данными создают каждую заявку один раз (тест с двумя задачами и реальной базой).
11. Повтор ошибочных строк: строка с `vehicle_unknown` не загружается; после создания автомобиля следующий запуск её загружает; ошибочные строки в базу не пишутся.
12. `ImportRun` пишется на каждый запуск: время, прочитано, загружено, пропущено, с ошибкой, `ErrorCode`, `Log` (строки `<строка>:<код>`, не длиннее 4000 символов, при превышении остаются первые строки, которые влезают, полное число ошибок хранит `Failed`); журнал отдаётся от новых к старым, не больше 50.
13. Сбои источника: недоступная сеть, неверный ключ, нет доступа к таблице, неверный идентификатор таблицы, отсутствующий лист дают коды `sheet_unavailable` или `sheet_access_denied`, запуск записывается в журнал, заявок не создаётся, приложение не падает, следующий запуск работает.
14. `ImportJob`: таймер срабатывает с периодом `import.autoMinutes` (подмена таймера), `0` не запускает, пересекающиеся запуски пропускаются, остановка при закрытии главного окна.
15. `ImportView`: кнопка недоступна во время запуска, по окончании показывает итог и строки ошибок словарным текстом, у `mechanic` и `admin` доступна, окно проходит проверку UIA.
16. Подключение к реальной форме и таблице по инструкции README: тестовая заявка из формы появляется в приложении после импорта. (ручной)

**Тесты:** `SheetParserTests` → 1; `ImportRulesTests` → 2-8; `ImportStoreTests` → 9, 10; `ImportServiceTests` → 11-13; `ImportJobTests` → 14; `e2e/Fleet.UiTests/ImportFlowTests.cs` → 15 (с подменным источником, включаемым настройкой теста). Таблицы случаев пишутся в тестах.

**Не делать:** запись в таблицу и изменение формы, удаление или пометку обработанных строк в таблице, скачивание файлов с Диска, вебхуки и push-уведомления от Google, ручное сопоставление столбцов в интерфейсе (только `sheet.headers` в настройках).

---

### Слайс 4: обработка заявок механиком

**Файлы:** `Core/StatusRules.cs`, `ViewModels/Requests`, `RequestDetails`, окна `RequestsView`, `RequestDetailsView`, `ListRequests`, `GetRequest`, `ChangeStatus` в `FleetStore.cs`.

**Что делает:**

- `RequestsView`: таблица заявок (номер, автомобиль, категория, срочность, статус, дата). Фильтры: статус (`open` по умолчанию, `all`, `closed`, `rejected` или один из девяти статусов), срочность, категория, `query`. Порядок для открытых: срочность по убыванию (`high`, `medium`, `low`), затем `CreatedAt` по возрастанию, затем `Id`; для `closed` и `rejected`: `CreatedAt` по убыванию, затем `Id` по убыванию. Страница по 20 строк. Поиск `query` как в слайсе 2 и ещё по категории и описанию.
- `RequestDetailsView`: сведения о заявке, описание, журнал статусов, исполнитель, ссылка на вложение (`OpenAttachment`, если она есть), форма обработки.
- `ChangeStatus` (mechanic): целевое состояние `to`. Допустимые переходы:

| из             | в                                          |
| -------------- | ------------------------------------------ |
| `new`          | `accepted`, `rejected`                     |
| `accepted`     | `diagnosing`, `rejected`                   |
| `diagnosing`   | `needs_repair`, `waiting`, `rejected`      |
| `needs_repair` | `in_repair`, `waiting`                     |
| `waiting`      | `needs_repair`, `in_repair`                |
| `in_repair`    | `waiting`, `checking`                      |
| `checking`     | `closed`, `in_repair`                      |
| `closed`       | нет                                        |
| `rejected`     | нет                                        |

  Обязательные поля: в `needs_repair` нужен `diagnosisText`, в `checking` нужен `workDoneText`, в `rejected` нужен `rejectReason`. `accepted` записывает исполнителя (`AssignedUserId`), `closed` записывает `ClosedAt`. Каждое изменение пишет `StatusChange` и обновляет `UpdatedAt`. Если заявка уже в целевом состоянии, ничего не меняется.
- `OpenAttachment`: проходит `SafeLink` и открывает ссылку в браузере по умолчанию через `ILauncher`; недопустимая ссылка не открывается, показывается как текст.
- `admin` видит список и карточки, но форма обработки ему недоступна.
- Если заявку тем временем изменил другой клиент, команда читает актуальное состояние: недопустимый переход даёт `transition_not_allowed`, окно перечитывает заявку.

**Критерии приёмки:**

1. `RequestsView`: доступен `mechanic` и `admin`; фильтры по статусу, срочности, категории работают; по умолчанию показываются открытые заявки.
2. Порядок и страницы: порядок открытых и закрытых по правилам выше проверен таблицей, на странице 20 строк, страница за пределами диапазона недостижима, кнопки «назад» и «вперёд» отключаются на краях.
3. Поиск `query`: регистр, NFC и NFD, другие алфавиты, спецсимволы буквальны, запрос в 10000 символов не падает.
4. `RequestDetailsView`: сведения, журнал статусов и исполнитель отображаются, описание с символами разметки (`<`, `&`, `{`) выводится как текст.
5. Переходы: `StatusRules` проверен по всем 81 парам статусов; допустимый переход меняет статус, пишет `StatusChange` и `UpdatedAt`; недопустимый даёт `transition_not_allowed`, ничего не меняет.
6. Обязательные поля: переход в `needs_repair` без `diagnosisText`, в `checking` без `workDoneText`, в `rejected` без `rejectReason` даёт код раздела 8, ничего не записано, введённое сохранено; лимиты 2000, 2000, 500, 500 на границе проходят, на единицу больше отклоняются; `partsNote` до 500.
7. `accepted` записывает исполнителя, `closed` записывает `ClosedAt`; изменение не затрагивает посторонние поля и посторонние заявки; `CreatedAt`, `ImportKey`, `VehicleId` неизменны.
8. Идемпотентность: повторная команда с тем же `to` ничего не меняет и не добавляет строку в `status_changes`.
9. Гонка: два клиента принимают одну заявку одновременно (тест с реальной базой), заявка принята один раз, второй клиент получает результат «уже в этом состоянии» без ошибки.
10. `admin` открывает список и карточку, но `ChangeStatus` ничего не делает и в окне нет формы обработки.
11. `OpenAttachment`: допустимая ссылка передаётся `ILauncher`, недопустимая нет и выводится как текст, заявка без ссылки не показывает кнопку.
12. Пустой список и пустой результат фильтра имеют разный текст; статус выводится текстом и формой, а не только цветом; окна `RequestsView` и `RequestDetailsView` проходят проверку UIA.

**Тесты:** `StatusRulesTests` → 5 (таблица пар); `RequestsTests` → 1-4, 6-8, 10-12; `StoreTests` (дополнения) → 5, 7, 8, 9; `e2e/Fleet.UiTests/MechanicFlowTests.cs` → 5 (полный путь `new` до `closed`), `AccessibilityTests.cs` → 12.

**Не делать:** назначение заявки другому механику, комментарии и чат, массовые операции, повторное открытие закрытой заявки, учёт запчастей и их заказ, скачивание вложений из Диска.

---

### Слайс 5: карточка автомобиля и история

**Файлы:** `Core/VehicleStateRule.cs`, `Core/RepeatRule.cs`, `ViewModels/VehicleDetails`, `History`, окна `VehicleDetailsView`, `HistoryView`, `GetVehicleCard`, `ListHistory` в `FleetStore.cs`.

**Что делает:**

- Состояние автомобиля считает `VehicleStateRule`: есть открытая заявка в статусе `in_repair` это `InRepair`; иначе есть любая открытая заявка (`new`, `accepted`, `diagnosing`, `needs_repair`, `waiting`, `checking`) это `Attention`; иначе `Ok`. Закрытые и отклонённые заявки не учитываются.
- `RepeatRule`: повторяющаяся неисправность это пара автомобиль и категория, у которой 3 и больше заявок (кроме `rejected`) с `CreatedAt` не раньше момента «сейчас минус 90 суток». Граница включена.
- `VehicleDetailsView`: сведения, состояние текстом, кнопка QR, активные неисправности, 10 последних закрытых заявок с диагнозом и работами, повторяющиеся категории.
- `HistoryView`: фильтры автомобиль, категория, период (`30d`, `90d`, `365d`, `all`, по умолчанию `90d`), охват (`finished` по умолчанию это `closed` и `rejected`, или `all`). Порядок: `CreatedAt` по убыванию, затем `Id`. Столбцы: автомобиль, категория, начало описания (`PreviewLine` 80), срок устранения (`ClosedAt` минус `CreatedAt`, у `rejected` прочерк), статус. Под таблицей перечень повторяющихся пар из текущего фильтра.

**Критерии приёмки:**

1. `VehicleStateRule`: таблица случаев (нет заявок, только закрытые и отклонённые, одна `new`, `waiting`, `in_repair` вместе с другими открытыми) даёт `Ok`, `Attention`, `InRepair` по правилу.
2. `RepeatRule`: две заявки не дают повтор, три за 90 суток дают, ровно 90 суток назад включено, 90 суток и 1 секунда исключено, `rejected` не считаются, разные категории и разные автомобили считаются раздельно.
3. `VehicleDetailsView`: сведения, состояние, активные неисправности, последние закрытые, повторяющиеся категории; описание с символами разметки выводится как текст.
4. Карточка неактивного автомобиля доступна для чтения с пометкой.
5. `HistoryView`: фильтры автомобиль и категория, период и охват из белых списков (перечисления в окне), по умолчанию `90d` и `finished`.
6. Порядок `CreatedAt` по убыванию и `Id`, 20 строк на страницу, пустой список и пустой результат фильтра имеют разный текст.
7. Срок устранения: таблица случаев `FormatDuration` (меньше часа, часы, дни и часы, у `rejected` прочерк).
8. Перечень повторяющихся пар под таблицей соответствует `RepeatRule` для выбранного фильтра.
9. Доступ `mechanic` и `admin`; пункт меню и кнопки соответствуют роли.
10. Окна `VehicleDetailsView` и `HistoryView` проходят проверку UIA, состояние не передаётся только цветом.

**Тесты:** `VehicleStateRuleTests` → 1; `RepeatRuleTests` → 2; `VehicleCardTests` → 3, 4, 9, 10; `HistoryTests` → 5-10; `FormatTests` (дополнения) → 7.

**Не делать:** редактирование истории, график, привязку документов и запчастей к записям.

---

### Слайс 6: уведомления

**Файлы:** `Presentation/Jobs/StaleJob.cs`, `NotificationPoller.cs`, `ViewModels/Notifications`, окно `NotificationsView`, уведомления в `FleetStore.cs` (`InsertImported` расширяется, `ScanStale`, списки и отметки), счётчик в `MainWindow`.

**Что делает:**

- При загрузке новой заявки (в той же транзакции `InsertImported`): каждому активному `mechanic` по уведомлению; для срочности `high` это `critical`, иначе `new_request`. Если после загрузки для пары автомобиль и категория выполняется `RepeatRule`, каждому активному `mechanic` и `admin` добавляется `repeat`.
- `ScanStale(now, staleHours)`: для заявок в статусе `new` с `ImportedAt` не позже `now` минус `staleHours` создаёт `stale` каждому активному `mechanic` и `admin`, один раз на заявку и пользователя (уникальный индекс). `StaleJob` вызывает его раз в 60 секунд, пока открыто главное окно.
- `NotificationPoller` раз в 30 секунд обновляет счётчик непрочитанных в `MainWindow`.
- `NotificationsView`: свои уведомления, порядок `CreatedAt` по убыванию. Непрочитанные отмечены текстом «Новое». `MarkRead(id)` и `MarkAllRead`. Двойной щелчок открывает заявку.
- В меню: «Уведомления» и число непрочитанных, если оно больше нуля.

**Критерии приёмки:**

1. Загрузка заявки: каждый активный `mechanic` получает по одному уведомлению (`critical` при `high`, иначе `new_request`), `admin` не получает, неактивные пользователи не получают.
2. `repeat`: после загрузки третьей заявки по паре автомобиль и категория за 90 суток все активные `mechanic` и `admin` получают `repeat` по этой заявке; на вторую заявку `repeat` нет; дублей нет.
3. `ScanStale`: заявка в `new` с `ImportedAt` старше `staleHours` (граница: ровно `staleHours` включена) создаёт `stale` для `mechanic` и `admin`; заявка в `accepted` и позже не создаёт; повторный вызов не дублирует; два клиента одновременно не создают дублей.
4. Транзакция: сбой при записи уведомления (подмена) откатывает и заявку, и журнал статуса.
5. `NotificationsView`: свои уведомления в порядке `CreatedAt` по убыванию, чужие не видны, пустой список имеет текст, страницы по 20.
6. Счётчик в меню: показывается число при непрочитанных и исчезает при нуле, обновляется опросом раз в 30 секунд (подмена таймера) и после `MarkRead`.
7. Отметка: `MarkRead(id)` своего уведомления ставит `ReadAt`, повтор даёт тот же результат, `MarkAllRead` отмечает все свои; чужое и несуществующее уведомление: `NotFound`, ничего не меняется.
8. Тексты уведомлений берутся из словаря с плейсхолдерами (номер заявки, автомобиль, категория), для каждого вида свой ключ.
9. `StaleJob` и `NotificationPoller` запускаются с интервалами 60 и 30 секунд и останавливаются при закрытии главного окна (подмена таймера).
10. Окно `NotificationsView` проходит проверку UIA, непрочитанное передаётся текстом, а не только цветом.

**Тесты:** `NotificationsTests` → 1-3, 5-8, 10; `StoreTests` (дополнения) → 4; `ImportJobTests` (дополнения) → 9.

**Не делать:** письма, SMS, push Windows, настройки подписок, выбор дежурного механика, звук.

---

### Слайс 7: аналитика и экспорт

**Файлы:** `Core/Analytics.cs`, `Core/CsvWriter.cs`, `ViewModels/Analytics`, окно `AnalyticsView`, экспорт в `HistoryView`, `LoadAnalyticsInput` и `ExportHistory` в `FleetStore.cs`.

**Что делает:**

- `AnalyticsView`: период (`30d`, `90d`, `365d`, по умолчанию `90d`), доступ `mechanic` и `admin`. Блоки таблицами: автопарк (активных автомобилей, из них `Ok`, `Attention`, `InRepair`), заявки (открытых, в статусе `new`, создано за период), категории по числу заявок за период, 10 автомобилей с наибольшим числом заявок за период, повторяющиеся неисправности (по `RepeatRule` на сейчас), среднее время до принятия (`CreatedAt` до первого `accepted`), средняя продолжительность ремонта (первый `in_repair` до первого `checking`), динамика: число созданных заявок по ISO-неделям в поясе `display.timeZone`.
- `ExportCsv` в `HistoryView` и `AnalyticsView`: CSV с теми же фильтрами, разделитель `;`, UTF-8 с BOM, ячейки, начинающиеся с `=`, `+`, `-`, `@`, табуляции или `\r`, получают префикс `'`. Не больше 50000 строк. Файл выбирается через `IFileSaver`.

**Критерии приёмки:**

1. `Analytics` на таблице случаев: пустые данные, одна заявка, граница периода (начало включено, конец исключён), заявки без `accepted` и без `in_repair` не входят в средние, деления на ноль нет, недели считаются по ISO в заданном поясе.
2. `AnalyticsView`: доступ `mechanic` и `admin`; период выбирается из перечисления, по умолчанию `90d`.
3. Все блоки выводятся таблицами; при отсутствии данных вместо чисел текст «нет данных», а не 0 для средних.
4. Числа и длительности идут через `Format`, даты показываются в поясе `display.timeZone`.
5. `CsvWriter`: таблица случаев (кавычки в значении, `;`, перевод строки, юникод, пустое значение, префикс `'` для `=`, `+`, `-`, `@`, `\t`, `\r`), BOM первым байтом.
6. Экспорт истории: те же фильтры и порядок, что `HistoryView`; больше 50000 строк даёт `export_too_large` и файл не создаётся; отмена выбора файла ничего не пишет; ошибка записи файла показывается сообщением.
7. Экспорт аналитики: CSV с теми же блоками, период из перечисления.
8. Окно `AnalyticsView` проходит проверку UIA, у таблиц есть подписи столбцов, при масштабе 200% нет потери содержимого. (ручной)

**Тесты:** `AnalyticsTests` → 1; `AnalyticsViewTests` → 2-4; `CsvWriterTests` → 5; `ExportTests` → 6, 7.

**Не делать:** графики, XLSX и PDF, настраиваемые отчёты, выгрузку по расписанию.

---

### Слайс E: эксплуатационная готовность

Слайс E делает продукт пригодным для постоянной работы: это не опциональная полировка. Значения берутся из таблицы нефункциональных требований раздела 1.

**Что собрать:** обработка сбоев базы и сети, обработчик необработанных исключений, журнал, проверка настроек и версии схемы при старте, проверка обновления, замеры производительности и параллелизма, версия продукта в окне.

**Критерии приёмки:**

1. Настройки проверяются при старте: неверное значение из `settings.json` открывает `SettingsWindow` с перечнем всех ошибок, наполовину запущенного приложения нет.
2. Журнал структурный JSON (уровень, время UTC, событие), файл в `%LOCALAPPDATA%\Fleet\logs`, ротация по дням, файлы старше 14 дней удаляются. Пишутся запуск, остановка, ошибки, запуски импорта. Данные пользователя (описания, имена, логины) и секреты (пароль базы, путь ключа, ключ) в журнал не попадают: тест подаёт «секретное» значение и ищет его в журнале.
3. Недоступная база при работе (код `database_unavailable`): окно показывает сообщение и кнопку «Повторить», данные открытых форм не теряются, команды не выполняются наполовину, после восстановления базы работа продолжается без перезапуска.
4. Необработанное исключение: окно ошибки с кратким текстом без стека и путей, запись в журнал, приложение закрывается корректно или остаётся рабочим, если ошибка в фоновой задаче; фоновые задачи (`ImportJob`, `StaleJob`, `NotificationPoller`) не роняют приложение при исключении.
5. Сбои таблицы и сети во время импорта и автоимпорта показываются в `ImportView` и не выводят диалоги поверх работы механика, автоимпорт повторяется по таймеру.
6. Версия схемы новее приложения (код `schema_newer`): приложение сообщает об этом и не работает с базой. Версия приложения и схемы видны в окне «О программе» и пишутся в журнал при старте.
7. Обновление: база и файл настроек, созданные предыдущим релизом (фикстура в `tests/Fleet.Tests/Fixtures`), открываются текущей версией без потери данных. Миграция, которая меняет данные, документирована в CHANGELOG с советом сделать копию.
8. Производительность: при 20000 заявках и 500 автомобилях открытие `RequestsView` (первая страница) укладывается в 300 мс на эталонном окружении; импорт 1000 новых строк за 10 секунд, повторный импорт 20000 известных строк за 5 секунд при подменённом источнике. Замер идёт тестом с допуском, порог записан в тесте. (CI: load)
9. Параллелизм: 5 копий приложения (5 хранилищ на одной схеме) параллельно читают списки и меняют разные заявки без ошибок и потери данных; одну заявку меняют по очереди. (CI: load)
10. Старт приложения до окна входа укладывается в 3 секунды на эталонном окружении без учёта сети. (CI: load)
11. Выход из приложения освобождает ресурсы: останавливает задачи по таймеру, закрывает хранилище, процесс завершается за 5 секунд.

**Тесты:** `SettingsTests` (дополнения) → 1; `LoggingTests` → 2; `FaultsTests` → 3-5, 11; `DbTests` (дополнения) → 6; `UpgradeTests` → 7; `e2e/Fleet.UiTests/LoadTests.cs` → 8-10. Сбои создаются подменой (недоступный путь, заблокированное хранилище, источник с исключением), а не поломкой окружения.

**Не делать:** резервное копирование внутри приложения (в README пример `pg_dump` для планировщика Windows), автообновление, телеметрию и отправку отчётов об ошибках, шифрование базы.

---

### Слайс D: документация на английском

Слайс не меняет код продукта.

**Файлы:** `README.md`, `CONTRIBUTING.md`, `SECURITY.md`, `CHANGELOG.md`, `LICENSE`, шаблоны issue и pull request (только английский).

**Что делает:**

- README: описание, возможности, требования (Windows, PostgreSQL, Google-аккаунт), установка и первый запуск, подробная инструкция по подключению Google Формы и Таблицы (создание сервисного аккаунта и ключа, доступ сервисного аккаунта к таблице только на чтение, ссылка на форму с подставленным номером автомобиля и шаблон `{fleetNumber}`, названия столбцов и значения срочности), таблица всех полей `settings.json` и переменных окружения, резервная копия базы командой `pg_dump` и восстановление, обновление, разработка, тесты, вклад. Структура по руководствам из раздела 11.
- CONTRIBUTING: как запустить `gate`, формат коммитов, как добавить ключ словаря, как добавить тест. SECURITY: как сообщить об уязвимости, поддерживаемые версии, предупреждение о правах пользователя базы и хранении ключа сервисного аккаунта. CHANGELOG: формат Keep a Changelog, версии SemVer, каждая миграция схемы отмечена и сопровождена советом сделать копию.

**Критерии приёмки:**

1. Документы существуют и содержат разделы из списка выше. (ручной)
2. Каждое поле `settings.json` и переменная окружения, которые читает код, описаны в README, и наоборот. Тест сверяет списки.
3. Инструкция по подключению формы и таблицы выполнена на чистом Google-аккаунте с нуля, тестовая заявка доходит до приложения. (ручной)
4. Ссылки в документах рабочие. (CI: links)
5. SECURITY называет канал приватного сообщения об уязвимости и поддерживаемые версии. README предупреждает, что приложение подключается к базе напрямую и ограничения ролей не заменяют права пользователя базы. (ручной)

**Тесты:** `DocsEnvTests` → 2 (список полей настроек и переменных из кода против таблиц README).

**Не делать:** переводы (слайс L), сайт документации, видео.

---

### Слайс L: локализация документов

Продукт одноязычный, поэтому слайс переводит только документы. До него в репозитории английские исходники, после него русские переводы рядом.

**Что собрать:**

- Переводы `README.ru.md`, `CONTRIBUTING.ru.md`, `SECURITY.ru.md`, `CHANGELOG.ru.md` с первой строкой `<!-- i18n-source: NAME.md sha256:<12 hex> -->`.
- Владелец меняет в шапке `tech.md` строку на `Локализация: включена` и поднимает версию.

**Критерии приёмки:**

1. Все четыре перевода существуют, хеш в первой строке равен хешу исходника. (CI: gate)
2. `docs` в режиме `включена` зелёный: структура заголовков и число блоков кода совпадают, команды, имена файлов, полей настроек не переведены. (CI: gate)
3. Переводы вычитаны носителем языка или владельцем. (ручной)
4. В `tech.md` стоит `Локализация: включена`, версия поднята. (CI: gate)

**Не делать:** перевод `tech.md`, интерфейса на другие языки, переключатель языка.

---

### Слайс R: релиз и приёмка

Слайс не меняет код продукта, кроме номера версии.

**Что собрать:** конвейер релиза по разделу 20, инструкция установки и отката в README, релиз-кандидат и приёмочный прогон.

**Критерии приёмки:**

1. Все слайсы закрыты, основная ветка зелёная по `gate-full`, `audit`, `secrets`, `mut`. (CI: gate)
2. Релиз по тегу создаёт архив `Fleet-<версия>-win-x64.zip` (self-contained) с файлом контрольных сумм SHA-256 и текстом релиза из CHANGELOG. (CI: release)
3. Версия в `Fleet.App.csproj`, верхняя запись CHANGELOG и тег совпадают, иначе релиз падает. (CI: release)
4. Архив распаковывается и запускается на чистой Windows 10 или 11 без установки .NET, окно входа открывается. (ручной)
5. Обновление с предыдущего релиза проверено на копии реальной базы и файла настроек. (ручной)
6. Релиз-кандидат отработал 7 дней в целевом окружении с реальной формой без блокирующих дефектов. (ручной)
7. Ревью безопасности по таблице раздела 18 проведено, `audit` и `secrets` чистые. (ручной)
8. Защита основной ветки включена, приватный репортинг уязвимостей включён. (ручной)
9. Установка выполнена по инструкции README, откат (предыдущая версия плюс резервная копия базы) проверен. (ручной)

**Не делать:** новые функции, установщик MSI и подпись кода, автоматическую публикацию в сторонние магазины.

---

## 16. Ревью после каждого слайса

Отдельным заходом в новом контексте: ревьюер читает `tech.md`, дифф слайса и результат `gate-full`, но не историю рассуждений автора. Слайс готов, гейт зелёный. Задача захода: искать проблемы, а не хвалить написанное.

Чек-лист:

1. Запросы и работа с драйвером хранилища только в слое данных. В окнах и моделях представления их нет, в XAML нет логики.
2. Имена полей совпадают с разделом 4, нет вариантов (`created_at` при `createdAt`, `content` при `body`).
3. Запросов к хранилищу в цикле нет.
4. Обработок ошибок, которые не бывают, нет. Реальные сбои обработаны там, где их разбирает слайс E.
5. Тесты проверяют критерии, а не повторяют реализацию. На каждый критерий с отказом есть тест на отказ. Выборочно ломается одно условие в реализации: хотя бы один тест краснеет. Утверждения конкретны (сравнение с ожидаемым значением), а не «значение существует».
6. Использованы общие элементы управления раздела 6, самописных элементов вместо них нет.
7. Мёртвого кода нет: неиспользуемые экспорты, компоненты, ключи словаря, стили. Заглушек, `TODO`, `FIXME` и закомментированного кода нет.
8. Файлов, абстракций и зависимостей сверх разделов 2 и 3 не появилось.
9. Безопасность (раздел 18): текст из таблицы и от пользователя выводится как текст; запросы параметризованы; ссылки открываются только через `SafeLink` и `ILauncher`; права проверяет `Permissions.Can` в каждой команде; пароли, ключи и данные пользователей не попадают в журнал и сообщения об ошибках.
10. Текст интерфейса (раздел 17): нет видимых строк вне словаря `ru` ни в коде, ни в XAML; даты и числа идут через `Format`.
11. Доступность (раздел 19): подписи осмысленны, порядок Tab совпадает с порядком чтения, состояние не передаётся только цветом, у окна есть заголовок и один `PageTitle`. Состояния «загрузка», «пусто», «ошибка», «успех» обработаны там, где они возможны.
12. `criteria` не называет критериев без тестов, покрытие и мутации не упали.
13. Исключения из покрытия обоснованы комментарием.

Формат находки: `blocker|follow-up`, `файл:строка`, что сломано, почему.

- `blocker` исправляется в том же заходе, затем гейт прогоняется заново, слайс не закрывается до зелёного CI.
- `follow-up` это проблема вне слайса. Ревьюер перечисляет её в отчёте, автор её не чинит. Решение о постановке в работу принимает владелец. Так хирургические правки из раздела 14 не нарушаются.
- Найденный баг получает регрессионный тест `BUG-<n>` (раздел 9).

---

## 17. Мультиязычность

Продукт одноязычный: язык интерфейса `ru`, переключателя языка нет. Документы выходят на двух языках: английские исходники и русские переводы. Перевод документов делается в слайсе L, перед релизом. Режим записан в шапке `tech.md` строкой `Локализация: отложена` или `Локализация: включена`.

Продукт, с первого слайса:

- Каждая видимая пользователю строка берётся из словаря `ru`: тексты, подписи элементов управления, заголовки окон, тексты пустых состояний, ошибки валидации, названия категорий по умолчанию. Литералов в коде и разметке XAML нет. Разметка получает текст привязкой `{Binding Texts[<ИмяКлюча>]}`, свойство `Texts` есть у `ViewModelBase`.
- Словарь типизирован: ключи это значения перечисления `MessageKey`, их полноту проверяет тест (у каждого значения есть строка, каждый ключ, названный в XAML, существует). Плейсхолдеры `{name}`. Ключ ошибки валидации строится как `Error_<КодPascalCase>` (код `description_required` даёт `Error_DescriptionRequired`, раздел 8). Заголовок окна: `Title_<Окно>`. Категории по умолчанию: `Seed_Category_Engine`, `Seed_Category_Transmission`, `Seed_Category_Brakes`, `Seed_Category_Suspension`, `Seed_Category_Electrics`, `Seed_Category_Body`, `Seed_Category_Other`.
- Функция перевода `Translator.T(Locale locale, MessageKey key, params ...)` получает язык параметром. Перечисление `Locale` содержит одно значение `Ru`, глобального «текущего языка» нет.
- Даты и числа форматирует `Format` через `CultureInfo.InvariantCulture` и заданный пояс, без зависимости от локали процесса.
- Данные пользователя (описания, названия категорий, имена) не переводятся.
- Исключения из запрета кириллических литералов в `src/` ровно два файла: `I18n/Messages.ru.cs` (словарь) и `Core/SheetHeaders.cs` (названия столбцов Google Формы и значения срочности по умолчанию, это данные формата внешнего источника, а не текст интерфейса).

Продукт, в слайсе L: подраздел вычеркнут, продукт одноязычный. Выбора языка, словарей других языков, шрифтового стека для других алфавитов и плюрализации нет. Счётчик непрочитанных уведомлений выводится числом рядом с названием, склонения слов не требуются; появилась фраза со склонением: `CONTRACT GAP`.

Документы:

- Список с переводами: README, CONTRIBUTING, SECURITY, CHANGELOG. Исключения: `LICENSE` (английский оригинал), шаблоны в `.github/` (только английский), `tech.md` (без перевода: его читают исполнитель и владелец на языке исходника).
- Файл без суффикса это исходник. Для документов списка исходник английский. Переводы лежат рядом: `NAME.ru.md`.
- Первая строка перевода: `<!-- i18n-source: NAME.md sha256:<12 hex> -->`. Хеш это первые 12 символов SHA-256 исходника, в котором `\r\n` заменён на `\n`. Исходник изменён: перевод обновляется и хеш пересчитывается, иначе `docs` красный.
- `docs` в режиме `включена` сверяет структуру: уровни и порядок заголовков, число блоков кода. Блоки кода, команды, имена файлов, полей настроек и переменных не переводятся. В режиме `отложена` проверяются только плейсхолдеры и наличие исходников, которые уже должны существовать по слайсам (после слайса D: README, CONTRIBUTING, SECURITY, CHANGELOG).
- Переводит исполнитель сессии в слайсе L. Перед релизом носитель языка или владелец вычитывает переводы.

---

## 18. Безопасность

Модель угроз. Защищаем пароль базы и ключ сервисного аккаунта, учётные записи сотрудников (хеши паролей), данные заявок и автомобилей, целостность журнала статусов. Поверхности: данные из Google Таблицы (их пишут анонимные водители), поле ссылки на вложение, окно входа, файл настроек, экспорт CSV, зависимости, конвейер релиза, поставляемый архив. Атакуют: аноним, который отправляет форму (мусор, разметка, огромные значения, ссылки на вредоносные сайты, формулы), пользователь с ролью mechanic (попытка выйти за права), владелец рабочего места без прав администратора. Вне модели: пользователь с паролем базы или ключом сервисного аккаунта, физический доступ к рабочему месту, компрометация Windows, PostgreSQL или аккаунта Google, вредоносный администратор, водитель с подлинной формой, который отправляет ложные заявки (механик отклоняет их). Приложение подключается к базе напрямую: ограничения ролей действуют в интерфейсе приложения, а не в самой базе. Это принятое ограничение, оно записано в README и SECURITY.

Универсальные меры и меры этого проекта. Колонка «где проверяется» содержит ID критериев.

| угроза                                           | мера                                                                                                                                   | где проверяется                   |
| ------------------------------------------------ | -------------------------------------------------------------------------------------------------------------------------------------- | --------------------------------- |
| Инъекция в запросы к хранилищу и командам        | только LINQ и интерполированный `FromSql`, `*Raw` и конкатенация запрещены, процессы запускаются с `ArgumentList`                       | S0A.5, S0A.8                      |
| Недоверенный текст из таблицы                    | выводится только как текст (`TextBlock`), без разметки; лимиты полей, обрезка описания при импорте, перенос длинных значений            | S3.6, S4.4, S5.3                  |
| Вредоносная ссылка во вложении                   | `SafeLink`: только `https` и хосты `drive.google.com`, `docs.google.com`; недопустимая ссылка отбрасывается при импорте и не открывается | S0A.12, S3.7, S4.11               |
| Формулы в CSV                                    | префикс `'` у ячеек, начинающихся с `=`, `+`, `-`, `@`, табуляции или `\r`                                                              | S7.5                              |
| Дубли и подмена загруженных заявок               | `ImportKey` с уникальным индексом, одна транзакция, `pg_advisory_xact_lock`, таблица не изменяется приложением                          | S3.8, S3.9, S3.10                 |
| Подбор пароля приложения                         | argon2id, `LoginThrottle`, одинаковый ответ на неверный логин, пароль и неактивного пользователя                                       | S1.2, S1.4, S1.7                  |
| Выход роли за права                              | матрица прав, проверка `Permissions.Can` в каждой команде, недоступные разделы скрыты                                                  | S1.9, S2.11, S4.10                |
| Утечка пароля базы и ключа сервисного аккаунта   | пароль только как блоб DPAPI, путь ключа хранится, а сам ключ не копируется; секреты не попадают в журнал и сообщения; ключ вне репозитория | S0A.14, S1.10, S1.12, SE.2        |
| Лишние права в Google                            | сервисный аккаунт с доступом к таблице только на чтение, область `spreadsheets.readonly`                                                | S3, SD.3                          |
| Утечка внутренностей в ошибках и журнале         | окна ошибок без стека и путей, журнал без данных пользователя и секретов                                                               | SE.2, SE.4                        |
| Подмена поставляемого архива                     | файл контрольных сумм SHA-256 в релизе, архив собирается в CI                                                                          | SR.2                              |
| Уязвимые зависимости                             | `audit` в CI и по расписанию, автоматические обновления зависимостей                                                                   | CI                                |
| Секреты в репозитории                            | `secrets` в CI, файлы настроек и ключей в `.gitignore`                                                                                 | CI                                |
| Взлом конвейера                                  | действия CI закреплены по SHA, права токена минимальны, нет запуска недоверенного кода с секретами                                     | ревью, слайс R                    |

`SafeLink.TryNormalize(url, out normalized)`:

- принимает только абсолютный адрес со схемой `https`, без имени пользователя и пароля, без явного порта кроме 443, без пробелов и управляющих символов, длиной не больше 500 символов;
- хост (после приведения к нижнему регистру) равен `drive.google.com` или `docs.google.com` ровно, поддомены и сходные имена (`drive.google.com.evil.example`) отклоняются;
- результат это `AbsoluteUri` без фрагмента `#...`;
- любое другое значение, `null` и пустая строка: `false`.

Аутентификация: да (вход в приложение).

- Способ входа: логин и пароль. Пароли хранятся только как хеши argon2id: память 19456 КиБ, 2 прохода, параллелизм 1, соль 16 байт, хеш 32 байта, строка в формате PHC.
- Перебор: `LoginThrottle` (5 неудач на логин за 15 минут, блок на 15 минут), одинаковый ответ на неверный логин, неверный пароль и неактивного пользователя, проверка против фиктивного хеша для неизвестного логина.
- Права: матрица «роль, действие» из раздела 4. Проверка в каждой команде модели представления, скрытая кнопка защитой не считается.
- Секреты: пароль базы шифруется DPAPI (`CurrentUser`) и лежит в файле настроек только как блоб; ключ сервисного аккаунта это отдельный файл, приложение хранит только путь к нему и читает его в память на время запроса. Секреты не попадают в журнал, сообщения об ошибках и CSV.
- Журнал аудита: события входа, выхода, управления пользователями и сохранения настроек с временем UTC и `user_id`, без паролей и введённых логинов (слайс 1).

Правила линтера (раздел 2, `Directory.Build.props`, `.editorconfig`, `BannedSymbols.txt`):

- запрет конкатенации и форматирования строк в запросах к хранилищу (`FromSqlRaw`, `ExecuteSqlRaw`, правило `EF1002`) и в вызовах оболочки (`Process.Start(string)`, `ProcessStartInfo.Arguments`, `UseShellExecute` с данными пользователя);
- запрет динамического исполнения кода (`Assembly.Load` из данных, Roslyn scripting, `Activator` по имени из данных);
- запрет `Skip` и аналогов в тестах (`xUnit1004`);
- запрет `TODO`, `FIXME`, `NotImplementedException` (`forbidden`).

---

## 19. Доступность и удобство использования

Цель: требования WCAG 2.2 AA, применимые к настольному интерфейсу, и стандартная доступность Windows (UI Automation).

Окна:

- У каждого окна уникальный заголовок из словаря. В окне один `PageTitle`.
- У каждого интерактивного элемента есть `AutomationProperties.Name` (или связь с подписью через `LabeledBy`), у таблиц названы столбцы. Декоративные элементы скрыты от средств чтения с экрана.
- Поля и ошибки по разделу 6. Подтверждение разрушительных действий через `ConfirmDialog` с отменой по умолчанию.
- Порядок Tab совпадает с порядком чтения, виден индикатор фокуса. Enter запускает главную кнопку окна, Esc закрывает диалог без изменений.
- Контраст текста 4.5:1, интерфейсных элементов 3:1. В режиме высокой контрастности Windows элементы используют системные цвета. Тема одна (светлая), переключателя нет.
- Область нажатия не меньше 24 на 24 эффективных пикселя. Информация не передаётся только цветом: статус заявки и непрочитанное уведомление имеют текст.
- Приложение учитывает масштаб экрана (`PerMonitorV2` в манифесте `app.manifest`), размер шрифта не меньше 12 pt. Окна работают при масштабе до 200% и размере 1280 на 720 без потери содержимого, длинное содержимое прокручивается.
- Сообщения об ошибках и успехе (`Notice`) объявляются средствам чтения с экрана (живая область UIA).

Проверки:

- `types` превращает предупреждения анализаторов XAML и привязок в ошибки.
- `e2e`: обход дерева UI Automation каждого окна из списка (`AccessibilityTests`): у каждой кнопки, поля ввода, списка и таблицы есть непустое имя и `AutomationId`, у окна есть заголовок, нет двух элементов с одним `AutomationId` в окне. Слайс, который добавляет окно или состояние, добавляет их в список.
- Клавиатура: `e2e` проходит основные сценарии (вход, смена статуса заявки, запуск импорта) только клавишами Tab, Shift+Tab, Enter, Space, Esc (`KeyboardTests`).
- Ревью смотрит то, что автоматика не ловит: осмысленность подписей, порядок фокуса, контраст, состояния без цвета, работу при масштабе 200%.

### Команды консоли

У приложения нет консольных команд, `Fleet.exe` запускает окно. Параметры запуска: `--help` показывает справку в окне сообщения, остальные параметры не поддерживаются.

---

## 20. CI/CD и релиз

CI это обязательный барьер: слайс закрыт, когда CI зелёный на ветке слайса.

Конвейер CI: триггеры `push` в основную ветку, `pull_request`, расписание раз в неделю. Все задания идут на `windows-latest`. Права токена только на чтение. Устаревшие запуски отменяются. Версия SDK берётся из `global.json`, зависимости ставятся по lock-файлу, кэш включён. Действия CI закреплены полным SHA коммита с версией в комментарии, обновления присылает бот обновления зависимостей. PostgreSQL для тестов ставится шагом задания (`choco install postgresql17` с паролем, сгенерированным в задании) и передаётся тестам через `FLEET_TEST_DB`.

| job        | что запускает                          | зачем                                                                                   |
| ---------- | -------------------------------------- | --------------------------------------------------------------------------------------- |
| `gate`     | `gate`                                 | формат, линт, типы, документы, трассировка, тесты, покрытие                             |
| `e2e`      | `build`, затем `e2e`                   | собранное приложение, окна, доступность UIA. Скриншоты и журнал при падении сохраняются |
| `audit`    | `audit`                                | уязвимости зависимостей, в том числе по расписанию                                      |
| `secrets`  | `secrets`                              | секреты в истории                                                                       |
| `mutation` | `mut` на pull request                  | слабые тесты чистых модулей                                                             |
| `load`     | нагрузочные и ресурсные тесты слайса E | бюджет производительности, параллелизм, старт                                           |
| `links`    | проверка ссылок документов             | битые ссылки                                                                            |

Защита основной ветки (один раз, вручную): обязательные проверки `gate`, `e2e`, `audit`, `secrets`, `mutation`; слияние через pull request, даже если разработчик один; force push запрещён.

Релиз по тегу `v*.*.*`:

1. `gate` и `e2e`.
2. Проверка: версия в `Fleet.App.csproj`, верхняя запись CHANGELOG и тег совпадают.
3. `build`, архив `Fleet-<версия>-win-x64.zip` и файл контрольных сумм SHA-256.
4. Публикация релиза с архивом, суммами и текстом версии из CHANGELOG.

Права на запись (релизы) есть только у job'а релиза.

Деплой. Автодеплоя нет, владелец ставит релиз сам по инструкции README: распаковывает архив на рабочие места механика и администратора (установка .NET не требуется), настраивает `settings.json` через окно настроек, при обновлении сначала делает копию базы. Правила: секреты в настройках только в защищённом виде (DPAPI) и в отдельном файле ключа, миграции только вперёд и с резервной копией перед ними, откат это предыдущая версия плюс копия базы, обновляется сначала одно рабочее место, остальные после проверки.

Версионирование по SemVer. Новая миграция схемы попадает в CHANGELOG, README перед обновлением советует сделать резервную копию базы.
