# posh-crouton/furbot

![.Net](https://img.shields.io/badge/.NET-5C2D91?style=for-the-badge&logo=.net&logoColor=white)
![C#](https://img.shields.io/badge/c%23-%23239120.svg?style=for-the-badge&logo=csharp&logoColor=white) 
![Discord](https://img.shields.io/badge/Discord-%235865F2.svg?style=for-the-badge&logo=discord&logoColor=white)

Inspired by [erraineon/Beef](https://github.com/erraineon/Beef). Discord bot to periodically poll various sources for content and forward them to Discord channels. 

## 📋 Prerequisites

.NET 10.0 SDK. Get started with [script/dotnet-install.sh](./script/dotnet-install.sh) (Linux/MacOS) or [script/dotnet-install.ps1](./script/dotnet-install.ps1) (Windows) if you don't have it already. Docker deployments only require Docker with Linux container support.

## 🚀 Get started

* Get hooks using `git config core.hooksPath '$GIT_DIR/../hooks'`
* Restore tools using `dotnet tool restore`

## ▶️ Run

Generate a configuration template from the compiled options types, then copy it to the bot's working directory:

```bash
bash script/export-options.sh
cp appsettings.sample.json src/FurBot/appsettings.json
```

Fill in the credentials in `src/FurBot/appsettings.json` before running.

Prior versions required environment variables for configuration. These are still supported and take precedence over JSON configuration, but are not recommended because changes require an app restart to take effect. Use double underscores for nested keys, such as `Discord__Token` or `Gelbooru__Queries__123456789012345678`.

```bash
cd src/FurBot && dotnet run 
```

## 🧪 Test

No tests yet! 

### 📊 Coverage

To generate a coverage report, use `dotnet test --collect:"XPlat Code Coverage"`.

To render the coverage report, use `dotnet reportgenerator -reports:"**/coverage.cobertura.xml" -targetdir:"coveragereport" -reporttypes:Html` (prerequisite: `dotnet tool restore`). This will generate a coverage report at [/coveragereport/index.html](./coveragereport/index.html).

### 📈 Benchmarks

No benchmarks yet!

## 🛳️ Deploy

Copy the generated `appsettings.sample.json` to `appsettings.json` in the repository root and fill in your settings. Set `Database.ConnectionString` to `Data Source=/app/data/furbot.db` to store the database on the Docker volume.

Build and start the container from the repository root:

```bash
docker build -t furbot .; docker run --rm --user root --mount source=furbot-data,target=/app/data --entrypoint chown furbot app:app /app/data; docker run -d --name furbot --restart unless-stopped --mount "type=bind,source=$PWD/appsettings.json,target=/app/appsettings.json,readonly" --mount source=furbot-logs,target=/app/logs --mount source=furbot-data,target=/app/data furbot
```

### Updating an existing deployment

After `git pull`, run from the repository root:

```bash
docker build -t furbot .; docker stop furbot; docker rm furbot; docker run --rm --user root --mount source=furbot-data,target=/app/data --entrypoint chown furbot app:app /app/data; docker run -d --name furbot --restart unless-stopped --mount "type=bind,source=$PWD/appsettings.json,target=/app/appsettings.json,readonly" --mount source=furbot-logs,target=/app/logs --mount source=furbot-data,target=/app/data furbot
```

## ⚖️ Licensing

Copyright &copy; [posh-crouton](https://github.com/posh-crouton/) &amp; contributors, 2026. 

This project is released to you under the MIT license. 

No third party notices are known to apply. 

For more information, see [LICENSE.md](./LICENSE.md).
