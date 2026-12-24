# Сравнение платформ

**EXPERIMENTALLY CONFIRMED**. На каждой стороне по 240 процессов, 270 логических вызовов, 585 TCP-соединений, 525 полных запросов с учётом 30 прогревов. В шести конфигурациях по 80 процессов. Сравнение [по каждой строке](version-comparison.md) не выявило DIFFERENT BEHAVIOR по числу попыток, блоков, полных запросов, байтам тел, исходам или числу изменений. В V14 везде присутствовал ConnectionReset. В V07 первая операция чтения вернула один байт, следующая ноль.

**CONSISTENT**. Сильнее всего сопоставима пара 10.0.16 с одинаковыми TFM, версиями runtime, хешем Runner и коммитом runtime. Для 8 и 9 одновременно менялись ОС и патч. Linux в Docker Desktop на Windows отличается от нативной Linux Mint. Измерялись локальные сокеты в сетевом пространстве контейнера. Выделить независимый эффект ядра, планировщика или среды виртуализации нельзя. Производительность, FIN/RST и другие протоколы **NOT MEASURED**.

## Повторение контейнерной серии

После [сборки Windows](README.md) для каждого TFM использовались локальные [образы](environment-inventory.md). Пример для одной конфигурации в PowerShell. Для 8 замените net10.0, версию и образ на net8.0, 8.0.31 и sdk:8.0. Для 9 — net9.0, 9.0.0 и aspnet:9.0.

```powershell
$bin = (Resolve-Path src/HttpRetry.Runner/bin/Release/net10.0).Path
$out = (New-Item -ItemType Directory "results/docker-$([guid]::NewGuid())").FullName
docker run --rm --pull=never --network none -e DOTNET_NOLOGO=1 -e DOTNET_CLI_TELEMETRY_OPTOUT=1 -v "${bin}:/app:ro" -v "${out}:/work" -w /work mcr.microsoft.com/dotnet/sdk:10.0 dotnet --fx-version 10.0.16 /app/HttpRetry.Runner.dll compare --runtime 10.0.16 --iterations 5
```

## Отдельная серия на Linux Mint x64

Для точного сравнения перенесите каталоги bin/Release/netX.0 из тех же сборок без apphost. Нужен только соответствующий Microsoft.NETCore.App. Из корня перенесённого проекта при сохранении структуры выполните следующие команды.

```bash
dotnet --list-runtimes
dotnet --fx-version 10.0.16 src/HttpRetry.Runner/bin/Release/net10.0/HttpRetry.Runner.dll compare --runtime 10.0.16 --iterations 5
```

Для независимой пересборки из исходников нужны SDK 10.0.405 и локальные targeting packs. Для 11 нужен SDK 11 с runtime 11.0.0. Скрипт выбирает SDK для 11 вне действия global.json. Запускайте только строки с имеющимися версиями. Для сопоставления с Windows приведены её патчи.

```bash
dotnet --info
dotnet --list-sdks
dotnet --list-runtimes
bash scripts/compare.sh 8.0.33 --iterations 5
bash scripts/compare.sh 9.0.23 --iterations 5
bash scripts/compare.sh 10.0.16 --iterations 5
bash scripts/compare.sh 11.0.0 --iterations 5
```

Для Windows 11.0.0 из каталога вне дерева с global.json выберите SDK 11 и передайте абсолютный путь к проекту, `-p:ResearchFramework=net11.0 -p:UseAppHost=false -c Release`. Запустите полученную DLL через `dotnet --fx-version 11.0.0` с аргументами `compare --runtime 11.0.0 --iterations 5`. Эти инструкции для .NET 11 не проверялись экспериментально.

Скопируйте каждый новый каталог results/<GUID> целиком в отдельную папку, например results/mint/<GUID>. Сохраните сведения о дистрибутиве и способе запуска. Проверьте копию через `./scripts/check-comparison.ps1 -Directory results/mint -Csv results/mint.csv`. Сверьте SHA-256 JSON до и после переноса. Не объединяйте данные с архивом контейнеров и не заменяйте ими исходные файлы.
