# HTTP-RETRY-004C · Сравнение версий и платформ

Один вызов POST без HttpContent при начальном EOF дал четыре полные доставки во всех шести средах. При пустом ByteArrayContent без Expect — одну. Обе формы передавали Content-Length 0. Исходники показывают одну и ту же проверку и в 11.0.0, но для неё нет экспериментальных данных.

[План](protocol.md) · [Инвентаризация](environment-inventory.md) · [Исходники](source-references.md) · [Механизм](runtime-source-comparison.md) · [Матрица](version-comparison.md) · [Платформы](platform-comparison.md) · [Статья](article-notes.md) · [Вопросы](open-questions.md)

## Данные и контроль

24 декабря 2026 года. План записан в 18:14:45 +03:00 перед серией. SHA-256 файла с LF — BE58F6EE6FCF5CC372F66A848C9BF843F7477217C2D1C2259DF7C33F5DDABE46. Предварительные, тестовые и регрессионные запуски исключены из зачётной выборки. Все зачётные запуски сохранены.

[Сырые данные Windows](raw/windows/) и [Docker Linux](raw/linux/) содержат 96 файлов по 5 Trials. В [summary.csv](summary.csv) одна строка на процесс. Calls и Tcp включают прогрев, Attempts, Blocks, Complete, Bytes и Outcome относятся к измеряемому вызову. Прогрев GET без тела. Socket — первый код по основной цепочке исключений. Полные цепочки сохранены в Outcomes. Для неприменимых полей используются null в JSON и NOT AVAILABLE в CSV. Все необходимые счётчики событий доступны в измеренных версиях.

480 процессов из плановых 640, 540 SendAsync и RequestStart, 1170 соединений, 1200 попыток заголовков и принятых блоков, 1050 полных запросов вместе с прогревом. Зачётных полных — 990. Тела — 240 байтов. В 30 наблюдениях на сценарий совпали счётчики доставки и категория исхода. Вывод ограничен проверенными условиями.

## Запуск Windows из корня

Используется SDK 10.0.405 с установленными targeting packs и runtime. Укажите доступные точные версии. Для автономной сборки нужен соответствующий локальный reference pack.

```powershell
New-Item results -ItemType Directory -Force | Out-Null
foreach ($version in '8.0.33','9.0.23','10.0.16') {
    $tfm = "net$(([version]$version).Major).0"
    dotnet build src/HttpRetry.Runner -c Release -p:ResearchFramework=$tfm -p:UseAppHost=false -p:NuGetAudit=false -p:RestoreSources="$PWD/results"
    if ($LASTEXITCODE) { throw $tfm }
    dotnet --fx-version $version "src/HttpRetry.Runner/bin/Release/$tfm/HttpRetry.Runner.dll" compare --runtime $version --iterations 5
    if ($LASTEXITCODE) { throw $version }
}
```

Команда создаёт новый results/<GUID> на серию. Можно добавить `--case V04`. Несовпадение фактического патча или семейства останавливает запуск. После переключения профиля выполняйте сборку с восстановлением, поскольку obj общий.

## Проверка с PowerShell 7

```powershell
./scripts/check-comparison.ps1 -ExpectedConfigurations 6
./scripts/check-comparison.ps1 -Directory results/<GUID> -Csv results/new.csv
./scripts/check-comparison.ps1 -Directory results/<GUID> -Case V04 -Iterations 1
```

Замените пути с GUID фактическими. Проверка читает все вложенные каталоги V-серий. CSV создаётся без перезаписи. Сначала сверяются цепочки счётчиков и прогрев, затем метаданные и одинаковость планов. При совместном анализе для одного TFM требуется одна и та же DLL Runner. Независимые пересборки с иным хешем проверяйте отдельно. Кратность повторов не задана как требование. Для проверки вариаций сравнивайте Count каждой группы с числом итераций.

## Качество стенда

Release для net8.0, net9.0 и net10.0, по 50 тестов Windows на каждом. Пройден dotnet format --no-restore --verify-no-changes. Проверены list, run, выбор V16, отказ при неверном патче, все прежние матрицы по одной итерации и проверки архивов 002–004B. Скрипт Linux проверен на V11 сценария Expect под runtime 10.0.16. Тесты не фиксируют число транспортных повторов. В первой версии теста TFM считывался из testhost, поэтому проверку положительного пути перенесли в отдельный процесс Runner. Зачётный Runner проверки выполнял в собственных процессах.
