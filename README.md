# FleetMS

[![CI](https://github.com/gusiniegenitalii/FleetMS/actions/workflows/ci.yml/badge.svg)](https://github.com/gusiniegenitalii/FleetMS/actions/workflows/ci.yml)
[![Release](https://img.shields.io/github/v/release/gusiniegenitalii/FleetMS)](https://github.com/gusiniegenitalii/FleetMS/releases/latest)
[![License: MIT](https://img.shields.io/badge/license-MIT-blue.svg)](LICENSE)

Fleet is a Windows desktop application that tracks the technical condition of a vehicle fleet. Drivers report faults through a Google Form, the application imports the answers into PostgreSQL, and mechanics and administrators handle them from one place.

## How it works

1. A driver scans the QR code on a vehicle. The phone opens your Google Form with the vehicle number already filled in.
2. The driver picks a fault category, describes the problem, sets the urgency and, optionally, attaches a photo or video.
3. Google stores the answer in a Google Sheet.
4. Fleet reads new rows from the sheet (on a button click and on a timer) and saves them as requests in PostgreSQL.
5. A mechanic accepts a request, records the diagnosis and the repair, and closes it. The history of each vehicle builds up from closed requests.

## Features

- Two roles, mechanic and administrator, with user management.
- Directories of vehicles and fault categories. Fleet prints a QR code for each vehicle.
- Request import from Google Sheets, started by hand or by a timer, without duplicates.
- Request list with filters, diagnosis, repair and status tracking.
- Vehicle card with the fault history and a flag for repeating faults.
- In-app notifications for new, critical, stale and repeating requests.
- Analytics and CSV export.
- Daily JSON log files, 14 days of retention, with no passwords or personal data.

Fleet reads the sheet only. It never changes the form or the table.

## Requirements

- Windows 10 22H2 or Windows 11, x64, a screen of at least 1280 x 720.
- PostgreSQL 16 or newer. The release package includes a script that installs PostgreSQL 17 for you.
- A Google account that owns the form and the sheet.

## Install and first start

1. Download `Fleet-<version>-setup.exe` from the [latest release](https://github.com/gusiniegenitalii/FleetMS/releases/latest). The release also holds a portable `Fleet-<version>-win-x64.zip` and a `SHA256SUMS` file.
2. Prepare the database. If you have no PostgreSQL server yet, open an elevated PowerShell on the computer that will hold the database and run `install-postgres.ps1` (it sits next to `Fleet.exe` in the zip):

   ```powershell
   powershell -ExecutionPolicy Bypass -File .\install-postgres.ps1
   ```

   The script installs PostgreSQL 17, creates the user and the database, and prints the values for the settings window. Add `-AllowNetwork` when the mechanic and the administrator work on different computers.
3. Start Fleet and fill in the settings window (database host, port, name, user and password, then the sheet values from the next section).
4. Create the first administrator account when the application asks for it.

On the first start with an empty database, Fleet applies its migrations and adds the default fault categories (engine, transmission, brakes, suspension, electrics, body, other).

## Connect the Google Form and Sheet

Fleet reads the form answers from a Google Sheet through the Google Sheets API, on behalf of a service account with read-only access.

1. Create a Google Form with these questions: vehicle number, fault category, description, urgency (`Низкая`, `Средняя`, `Высокая`, which mean low, medium and high), and an optional photo or video. Link the answers to a Google Sheet.
2. In Google Cloud, enable the Google Sheets API, create a service account and download its JSON key. Keep the key on your computer and never commit it.
3. Open the sheet and share it with the `client_email` address from the key as a **Viewer**. If the sheet is open to everyone with the link as a reader, the key file is optional.
4. In the Fleet settings window, enter the spreadsheet ID (the part of the sheet URL between `/d/` and `/edit`), the tab name, the path to the key file and the sheet time zone, for example `Asia/Novokuznetsk`.
5. Make the sheet column names match `sheet.headers`. Case, surrounding spaces and column order do not matter. The defaults are `Отметка времени`, `ID Автомобиля`, `Категория неисправности`, `Описание неисправности`, `Срочность` and `Фото / Видео неисправности`.
6. Put the form link with the `{fleetNumber}` placeholder into `form.urlTemplate`. Fleet builds the vehicle QR code from it. To get the link, open the form, choose **Get pre-filled link**, enter any value in the vehicle question and replace that value with `{fleetNumber}`.
7. The vehicle number and the category in the sheet must match the vehicle and category directories in Fleet. Rows that do not match are listed with the reason and retried on the next import.
8. Submit a test request through the form, open the **Import** section in Fleet and click the refresh button. The request appears in the list.

## Settings

Fleet stores its settings in `%APPDATA%\Fleet\settings.json`. Only an administrator can change them in the application. A damaged file moves to `settings.json.bad` and Fleet asks for the values again.

| Field | Default | Meaning |
| --- | --- | --- |
| `database.host` | none | PostgreSQL host name or address. |
| `database.port` | `5432` in the installer file | PostgreSQL port, 1 to 65535. |
| `database.name` | none | Database name. |
| `database.user` | none | Database user. |
| `database.passwordProtected` | none | Database password, encrypted for the current Windows user. The application writes it, you never edit it by hand. |
| `sheet.spreadsheetId` | none | ID of the Google Sheet with the form answers. |
| `sheet.tabName` | `Ответы на форму (1)` | Name of the tab with the answers. |
| `sheet.serviceAccountKeyPath` | empty | Path to the service account JSON key. Fleet stores the path and never copies the key. |
| `sheet.timeZone` | none | Time zone of the sheet, an IANA or Windows zone ID. |
| `sheet.headers.timestamp` | `Отметка времени` | Column with the submission time. |
| `sheet.headers.vehicle` | `ID Автомобиля` | Column with the vehicle number. |
| `sheet.headers.category` | `Категория неисправности` | Column with the fault category. |
| `sheet.headers.description` | `Описание неисправности` | Column with the description. |
| `sheet.headers.urgency` | `Срочность` | Column with the urgency. |
| `sheet.headers.attachment` | `Фото / Видео неисправности` | Column with the photo or video link. |
| `form.urlTemplate` | none | HTTPS form link that contains `{fleetNumber}`. |
| `import.autoMinutes` | `5` | Minutes between automatic imports while the main window is open. `0` turns them off. Allowed range: 0 to 1440. |
| `alerts.staleHours` | `4` | Hours after which an unprocessed request counts as stale. Allowed range: 1 to 720. |
| `display.timeZone` | the sheet time zone | Time zone for dates in the application. |

### Environment variables

| Variable | Used by | Meaning |
| --- | --- | --- |
| `FLEET_SETTINGS_PATH` | the application | Path of another settings file instead of `%APPDATA%\Fleet\settings.json`. |
| `FLEET_TEST_SHEET` | the application, UI tests | Path of a file that replaces the Google Sheet. For tests only, leave it unset in normal use. |
| `FLEET_TEST_DB` | UI tests | Connection string of the test database. |
| `FLEET_APP_PATH` | UI tests | Path of the application under test. |

## Backup and restore

Fleet has no built-in backup. Schedule a daily `pg_dump` in the Windows Task Scheduler:

```powershell
pg_dump --host <server> --username <user> --format custom --file D:\backup\fleet-$(Get-Date -Format yyyyMMdd).dump <database>
```

`pg_dump` reads the password from the `PGPASSWORD` environment variable or from `%APPDATA%\postgresql\pgpass.conf`. Restore with `pg_restore --clean --dbname <database> <file>.dump`.

## Upgrade

Install the new version over the old one. Fleet applies the new migrations on the first start. When a migration changes existing data, [CHANGELOG.md](CHANGELOG.md) says so, and you should copy the database first. A database that is newer than the application stays closed, and Fleet tells you why.

The **About** button in the main window shows the application and schema versions. Logs live in `%LOCALAPPDATA%\Fleet\logs`.

## Security notice

Fleet connects to the database directly. The roles inside the application limit what the interface offers, but they do not replace database permissions. Give the database user only the rights Fleet needs, and keep the service account key out of shared folders. To report a vulnerability, read [SECURITY.md](SECURITY.md).

## Development

You need Windows, the .NET SDK from [global.json](global.json) and PostgreSQL for the UI tests. [just](https://github.com/casey/just) runs the checks, and [CONTRIBUTING.md](CONTRIBUTING.md) explains the workflow.

```powershell
just types   # build with warnings as errors
just test    # unit tests
just cov     # tests with the coverage gate
just fmt     # check formatting
just lint    # analyzers and forbidden-pattern checks
just build   # self-contained win-x64 publish into artifacts/app
```

The UI tests in `e2e/` drive the real application with FlaUI. The mutation tests run with Stryker (`just mut`). CI runs all of them for every pull request.

### Project layout

| Path | Content |
| --- | --- |
| `src/Fleet.Core` | Domain rules, validation and types with no I/O. |
| `src/Fleet.Data` | PostgreSQL access with Entity Framework Core and the migrations. |
| `src/Fleet.Sheets` | Reader for the Google Sheet. |
| `src/Fleet.Presentation` | View models, dictionaries of interface texts and the startup flow. |
| `src/Fleet.App` | The WPF application. |
| `tests/` | Unit and integration tests. |
| `e2e/` | UI tests. |
| `scripts/` | Repository checks and `install-postgres.ps1`. |
| `installer/` | Inno Setup script and default settings. |
| `tech.md` | The project specification. |

## Contributing

Pull requests are welcome. Read [CONTRIBUTING.md](CONTRIBUTING.md) first.

## License

[MIT](LICENSE)
