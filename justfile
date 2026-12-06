set windows-shell := ["powershell.exe", "-NoLogo", "-Command"]

default:
    just --list

fmt:
    dotnet format --verify-no-changes

fmt-write:
    dotnet format

lint:
    dotnet format analyzers --verify-no-changes --severity warn

types:
    dotnet build -c Release -warnaserror

test:
    dotnet test tests/Fleet.Tests -c Release

build:
    dotnet publish src/Fleet.App -c Release -r win-x64 --self-contained -o artifacts/app

gate: fmt lint types test
