# Воспроизведение HTTP-RETRY-006

## Точная среда

Для запуска приложений нужны SDK Windows x64 11.0.100 и runtime Linux x64 11.0.0. На Windows переносимый SDK включает runtime и ASP.NET Core для пятого примера. На Linux использован контейнер Docker Desktop, Engine 29.10.2, ядро 6.18.58.1-microsoft-standard-WSL2 x86_64. Ни образ, ни его штатный SDK 10 не определяют runtime опыта. В контейнере непосредственно вызван /tmp/net11/dotnet с извлечённым runtime 11.0.0.

Ссылки из [манифеста Microsoft](https://builds.dotnet.microsoft.com/dotnet/release-metadata/11.0/releases.json). Архивы в Git не входят. Сверьте SHA-512 командой `Get-FileHash -Algorithm SHA512` до распаковки.

- [Windows SDK ZIP](https://builds.dotnet.microsoft.com/dotnet/Sdk/11.0.100/dotnet-sdk-11.0.100-win-x64.zip) — `5CDD9122C84873F090038548EBE8A4786E5C50A6B1B9792CA2C6DAB82FD74A0D7F1D6CDF59E7DCD25E4903DD44F37AF5D7ED73ECD3BCA4D0CCE948B5572452C3`
- [Linux runtime tar.gz](https://builds.dotnet.microsoft.com/dotnet/Runtime/11.0.0/dotnet-runtime-11.0.0-linux-x64.tar.gz) — `D0846E7AD4A6B07FE3FB7C033A381E6938EC16AFBE0B7F7454FF2F9B58247CBBC35758CC785AF424385C4572C801060CBD656A822EF624F4907D3CC10A16A080`

## Сборка и Windows

PowerShell 7 из корня. Если SDK 11 установлен, пропустите первые две строки. В опыте ZIP извлечён в results/006-tools/win и этот каталог добавлен в PATH только для данного процесса. Убедитесь, что dotnet --version в каталоге профиля выводит 11.0.100. Для точной версии в системе с несколькими SDK можно использовать выделенный переносимый SDK. Сборка тестов требует пакетов NuGet или заполненного кэша. Для запуска одной матрицы можно вместо решения собрать ../../src/HttpRetry.Runner.

```powershell
$env:DOTNET_ROOT = (Resolve-Path results/006-tools/win).Path
$env:PATH = "$env:DOTNET_ROOT;$env:PATH"
Push-Location scripts/net11
try {
    dotnet --version
    dotnet build ../../HttpRetry.slnx -c Release -p:ResearchFramework=net11.0 -p:UseAppHost=false
    if ($LASTEXITCODE) { throw 'Build failed' }
    dotnet test ../../HttpRetry.slnx --no-build -c Release -p:ResearchFramework=net11.0 -p:UseAppHost=false
    if ($LASTEXITCODE) { throw 'Tests failed' }
} finally { Pop-Location }
./scripts/check-examples.ps1 -Framework net11.0 -Runtime 11.0.0
$bin = (Resolve-Path src/HttpRetry.Runner/bin/Release/net11.0).Path
dotnet --fx-version 11.0.0 "$bin/HttpRetry.Runner.dll" compare --runtime 11.0.0 --iterations 5
```

В архивном запуске сборка использовала локальный источник через `-p:RestoreSources="$repo/results" -p:NuGetAudit=false`, где $repo — корень. Это изолированное восстановление из кэша, не проверка уязвимостей зависимостей. При смене профиля заново выполните build с восстановлением. Внешние параметры не меняют исходники runtime.

## Docker Linux из той же сборки

Используйте уже доступный образ с указанным digest. Разместите проверенный tar.gz по пути ниже. Каталог с бинарниками и архив монтируются только для чтения. Во временном контейнере с отключённой сетью сохраняется loopback.

```powershell
$repo = $PWD.Path
$dir = (New-Item -ItemType Directory "results/linux11-$([guid]::NewGuid())").FullName
$tar="$repo/results/006-tools/dotnet-runtime-linux-x64.tar.gz"
$image='mcr.microsoft.com/dotnet/sdk@sha256:75e4e163eab3277548a21815b44d3ac4aef3ecfd86150ab7543ba9074555dc2e'
$cmd='mkdir /tmp/net11 && tar -xzf /runtime.tar.gz -C /tmp/net11 && export DOTNET_ROOT=/tmp/net11 && /tmp/net11/dotnet --list-runtimes && /tmp/net11/dotnet --fx-version 11.0.0 /app/HttpRetry.Runner.dll compare --runtime 11.0.0 --iterations 5'
docker run --rm --pull=never --network none -v "${bin}:/app:ro" -v "${tar}:/runtime.tar.gz:ro" -v "${dir}:/work" -w /work $image sh -ec $cmd
```

При наличии отдельного Linux SDK 11 можно собрать заново командой `bash scripts/compare.sh 11.0.0 --iterations 5`. Такой запуск не воспроизводит гарантию одного хеша Runner для пары ОС. Баш-скрипт проверен синтаксически, зачётная серия использовала команду Docker выше.

## Контроль

CLI создаёт results с новым идентификатором в текущей рабочей папке. В контейнере это подкаталог $dir/results. Скопируйте все 16 JSON из каждой новой серии в отдельные каталоги вне архивов. Запускайте проверку отдельно на каждом либо совместно под одним родительским каталогом. Например, для двух новых серий под results/repeat выполните следующую команду.

```powershell
./scripts/check-comparison.ps1 -Directory results/repeat -ExpectedConfigurations 2 -Csv results/repeat.csv
```

Для опубликованного набора исходные файлы уже находятся в репозитории. Из корня вызовите `./scripts/check-006.ps1` и `./scripts/check-publication-tables.ps1`. Первый скрипт повторно экспортирует два CSV в results, сверяет содержимое с архивами и выводит число различных комбинаций метрик, без предписанного количества повторов. Второй проверяет фиксированные числа публикации.
