# Changelog

All notable changes of the product are listed here, newest first.

## 0.1.2 - 2026-12-17

- The default categories (engine, transmission, brakes, suspension, electrics, body, other) are now added at the first start, so the category lists are no longer empty. They are added only when the table of categories is empty.
- No migration in this release changes existing data.

## 0.1.1 - 2026-12-15

- The settings can be changed after the first start: the main window has a "Settings" button (only an administrator can edit the values).
- `install-postgres.ps1` no longer needs winget: it downloads the official PostgreSQL 17 installer and checks its checksum.
- No migration in this release changes existing data.

## 0.1.0 - 2026-12-14

- Operational readiness: structured JSON log with daily files and 14 days of retention; a message with a "Repeat" button when the database is
  unreachable; a short error window instead of a crash on an unexpected exception; background tasks no longer stop the application;
  the "About" window with the application and schema versions; the settings window lists every wrong value found at start.
- First release: requests import from the Google Sheet, processing by the mechanic, vehicle cards and history, notifications, analytics and export.
- The table can be read by its link when it is open to everyone who has the link as a reader: the key file of a service account is optional. A key file in the settings still makes the application read as the service account.
- A Windows installer that can also install PostgreSQL and create the database.
- No migration in this release changes existing data.

## Before you upgrade

A migration that changes or removes existing data is always named here. Before installing such a release make a copy of the database:

```powershell
pg_dump --host <host> --username <user> --format custom --file fleet-before-upgrade.dump <database>
```

The settings file (`%APPDATA%\Fleet\settings.json`) is read by every later release: a value that an old file lacks takes its default.
