set windows-shell := ["powershell.exe", "-NoLogo", "-Command"]

# The slice whose criteria must have tests; later slices stay open until they are built.
through := "0B"

default:
    just --list

fmt:
    dotnet format --verify-no-changes

fmt-write:
    dotnet format

lint:
    dotnet format analyzers --verify-no-changes --severity warn
    dotnet run --project scripts/Fleet.Checks -- forbidden

types:
    dotnet build -c Release -warnaserror

test:
    dotnet test tests/Fleet.Tests -c Release

cov:
    dotnet test tests/Fleet.Tests -c Release --settings coverlet.runsettings --collect:"XPlat Code Coverage"
    dotnet run --project scripts/Fleet.Checks -- coverage

docs:
    dotnet run --project scripts/Fleet.Checks -- check-docs

criteria:
    dotnet run --project scripts/Fleet.Checks -- check-criteria --through {{through}}

commit file:
    dotnet run --project scripts/Fleet.Checks -- check-commit-msg {{file}}

build:
    dotnet publish src/Fleet.App -c Release -r win-x64 --self-contained -o artifacts/app

mut:
    cd tests/Fleet.Tests; dotnet stryker --config-file ../../stryker-config.json

audit:
    dotnet restore --force-evaluate

secrets:
    gitleaks detect

hooks:
    lefthook install

gate: fmt lint types docs criteria cov

e2e: build
    dotnet test e2e/Fleet.UiTests -c Release

gate-full: gate build e2e
