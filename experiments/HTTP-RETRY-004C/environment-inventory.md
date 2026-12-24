# Инвентаризация окружения

До изменений выполнены dotnet --info, --list-sdks и --list-runtimes. Для чтения перечня рабочих нагрузок и WSL потребовалось повторение вне ограниченной оболочки. Ничего не устанавливалось.

- Windows 10.0.26300, win-x64. SDK 9.0.124, 9.0.320, 10.0.403 и 10.0.405. Выбран 10.0.405 (13555f31c6), MSBuild 18.9.25. Хост 10.0.16.
- Microsoft.NETCore.App x64 — 3.1.32, 6.0.36, 8.0.33, 9.0.22, 9.0.23, 10.0.14, 10.0.16. Для Microsoft.AspNetCore.App и Microsoft.WindowsDesktop.App те же версии начиная с 6.0.36. Для сравнений выбран один патч на семейство на каждой платформе.
- Доступны targeting packs 8.0.33, 9.0.23 и 10.0.16. Автономное восстановление с локальным источником проверено сборками. В кэше 13 пакетов тестового проекта. Стенд не требует ASP.NET.
- WSL2 Ubuntu 24.04.1 LTS x86_64 запущена, dotnet в PATH отсутствует. Нативная Linux Mint недоступна. Использован работающий Docker Desktop, linux/amd64, без pull и внешней сети. Другие найденные локальные runtime 10.0.5 и 10.0.15 не выбраны.
- .NET 11 **BLOCKED**. Не обнаружены SDK, runtime и образ для этой версии. Для измерения 11.0.0 нужны стабильный SDK 11.0.100 с targeting pack и Microsoft.NETCore.App 11.0.0 x64 на целевой ОС. Для проверки исходников использован v11.0.0.

## Сборки System.Net.Http

| Среда | Runtime | AssemblyVersion | FileVersion | Запись Worker |
|---|---|---|---|---|
| Windows | 8.0.33 | 8.0.0.0 | 8.0.3326.52219 | [JSON](environments/windows-net8.json) |
| Windows | 9.0.23 | 9.0.0.0 | 9.0.2326.52216 | [JSON](environments/windows-net9.json) |
| Windows | 10.0.16 | 10.0.0.0 | 10.0.1626.57010 | [JSON](environments/windows-net10.json) |
| Debian 12 | 8.0.31 | 8.0.0.0 | 8.0.3126.42015 | [JSON](environments/linux-net8.json) |
| Debian 12 | 9.0.0 | 9.0.0.0 | 9.0.24.52809 | [JSON](environments/linux-net9.json) |
| Ubuntu 24.04.5 LTS | 10.0.16 | 10.0.0.0 | 10.0.1626.57010 | [JSON](environments/linux-net10.json) |

Записи содержат полные InformationalVersion и SHA-256. Для 10.0.16 одинаковые версии и исходный коммит, разные платформенные DLL. На обеих ОС для каждого TFM использован один и тот же файл Runner, проверенный по SHA-256. [Привязка к исходникам](source-references.md).

## Использованные локальные образы

Теги подвижны. Зафиксированы RepoDigests из docker image inspect.

```text
mcr.microsoft.com/dotnet/sdk:8.0     sha256:78235e09001f52b6592c458ac010775ebac6725422e80cd0c1650590f67b2743
mcr.microsoft.com/dotnet/aspnet:9.0  sha256:d8f01f752bf9bd3ff630319181a2ccfbeecea4080a1912095a34002f61bfa345
mcr.microsoft.com/dotnet/sdk:10.0    sha256:75e4e163eab3277548a21815b44d3ac4aef3ecfd86150ab7543ba9074555dc2e
```

Образ aspnet использовался как носитель Microsoft.NETCore.App. Runtime дочерних процессов проверялся независимо от тега.
