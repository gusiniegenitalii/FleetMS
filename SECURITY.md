# Security policy

## Supported versions

Only the latest release receives security fixes. Please update before you report a problem.

## Report a vulnerability

Do not open a public issue for a vulnerability. Use GitHub private reporting instead: open the [Security tab](https://github.com/gusiniegenitalii/FleetMS/security) of the repository and choose **Report a vulnerability**. Describe the problem, the affected version and the steps to reproduce it.

After the fix ships, the release notes describe the problem.

## Deployment notes

- Fleet connects to PostgreSQL directly. The roles inside the application limit the interface and do not replace database permissions. Create a dedicated database user with only the rights Fleet needs.
- Fleet stores the database password encrypted for the current Windows user. It stores only the path of the service account key, never the key itself. Keep the key file in a folder that only the Fleet users can read, and never commit it.
- Give the service account read-only access to the sheet. Fleet requests the `spreadsheets.readonly` scope.
- Rows in the sheet come from anonymous drivers, so Fleet treats them as untrusted. It shows them as plain text, accepts only `https` links to Google Drive and Google Docs hosts, and protects CSV exports against formula injection.
