# Serenity.HomeAssistant

## Develop

Open `Serenity.HomeAssistant.slnx` in Visual Studio. Code, test, commit, push. CI builds and tests every push.

## Work on a library at the same time

```powershell
pwsh scripts/Use-Library.ps1 Some.Library   # opens Serenity.HomeAssistant.Dev.slnx; open Serenity.HomeAssistant.slnx to go back
```

## Release

```powershell
pwsh scripts/Publish-Release.ps1            # next patch, to the feed in release.json (github)
pwsh scripts/Publish-Release.ps1 nuget.org  # override the feed once
pwsh scripts/Publish-Release.ps1 -Bump minor
```

## New PC

`gh auth login`, clone. If the repo uses your own private packages, run `pwsh scripts/Connect-Feeds.ps1` once.
