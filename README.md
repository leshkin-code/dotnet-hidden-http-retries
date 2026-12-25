# Скрытые повторы HTTP-запросов в .NET

[Итоговый отчёт](HTTP-RETRY-006-FINAL.md) · [История dotnet/runtime#86714](experiments/HTTP-RETRY-UPSTREAM-001/upstream-research.md) · [Планы статей](docs/publications/README.md) · [Дальнейшие исследования](docs/future-research.md)

[Итоги исследования](docs/research-summary.md) · [Реестр доказательств](docs/evidence-index.md) · [Практическая диагностика](docs/diagnostics-guide.md) · [Идемпотентность](docs/idempotency-guide.md) · [Материалы для статей](docs/publications/README.md)

В исследовании 1185 запусков. В репозитории есть первичные данные 1105 запусков, ещё 80 описаны в историческом отчёте. [Таблицы](docs/publications/evidence-tables.md) разделяют вызовы, попытки, доставки и изменения состояния. Исследованные сборки .NET 8–11 работали под Windows и в контейнерах Docker Linux. В [серии 006](experiments/HTTP-RETRY-006/README.md) один POST без объекта HttpContent дал четыре полные доставки, с пустым объектом — одну. [Standalone reproduction in English](experiments/HTTP-RETRY-UPSTREAM-001/repro/README.md).

## Профиль .NET 11

Основной профиль остаётся на .NET 10. Для сборки всего решения и пяти примеров с установленным SDK 11 из корня используйте PowerShell 7.

```powershell
Push-Location scripts/net11
try {
    dotnet build ../../HttpRetry.slnx -c Release -p:ResearchFramework=net11.0 -p:UseAppHost=false
} finally { Pop-Location }
./scripts/check-examples.ps1 -Framework net11.0 -Runtime 11.0.0
```

Для точной серии нужен runtime 11.0.0. [Команды для Windows и Docker](experiments/HTTP-RETRY-006/reproduction.md). В 005 и более ранних отчётах статус .NET 11 указан на момент соответствующего исследования.

## Начать с небольшого примера

Из корня с SDK .NET 10 выполните `dotnet run -c Release --project examples/01-hidden-retries`. Клиент вызывает SendAsync один раз. Сравните calls, tcp и complete. Ошибка ResponseEnded при специально оборванном ответе ожидаема.

1. [Один GET и повторные доставки](examples/01-hidden-retries/README.md)
2. [POST с null и пустым контентом](examples/02-null-vs-empty-content/README.md)
3. [EventListener и счётчик сервера](examples/03-observing-http-events/README.md)
4. [Ожидание 100 Continue](examples/04-expect-continue/README.md)
5. [Сохранённый результат операции](examples/05-operation-deduplication/README.md)

Первые четыре проекта используют только локальный FaultServer. Для пятого нужен ASP.NET Core 10 из SDK. Он запускает отдельный учебный сервер. После сборки решения запустите `pwsh -File scripts/check-examples.ps1`. Для проверки архивных таблиц достаточно `pwsh -File scripts/check-publication-tables.ps1`.

[Уровни повторов](docs/retry-layers.md) · [Настройки клиента](docs/retry-control.md) · [Заблуждения](docs/myths-and-facts.md) · [Проверка перед открытием](docs/publication-checklist.md) · [MIT](LICENSE) · [Уведомление для фрагментов .NET](docs/dotnet-runtime-LICENSE.txt)

## Что наблюдалось

Сколько полных запросов получит сервер после одного `HttpClient.SendAsync` с буферизацией ответа? Репозиторий содержит учебный стенд и материалы исследования для серии технических статей.

На `Windows x64` с `.NET 10.0.16` при закрытии до начала ответа сервер получил **четыре GET** без объекта контента и **один** с пустым объектом. Для POST без контента и с пустым объектом длина на проводе была нулевой в обоих случаях. Доставок было четыре и одна соответственно. Каждый вариант проверен в пяти новых процессах. Версия runtime и момент отказа могут изменить результат.

[Как работает повтор](docs/retry-mechanism.md) · [Схема](docs/diagrams/retry-flow.md) · [Эксперименты A–C](experiments/HTTP-RETRY-003/README.md)

В [серии Expect](experiments/HTTP-RETRY-004A/README.md) один POST с непустым объектом дал четыре блока заголовков и ноль полных запросов при раннем закрытии. С пустым объектом и тем же заголовком Expect все четыре запроса были полными.

## Быстрый старт

Установите стабильный SDK `.NET 10`. Стенд использует стандартные библиотеки. Для восстановления тестов `xUnit` нужны пакеты `NuGet` или заполненный кеш. Для самих экспериментов не нужны внешняя сеть, учётные данные, повышенные привилегии или отдельный сервер.

```sh
dotnet restore
dotnet build -c Release --no-restore
dotnet test -c Release --no-build
dotnet format --verify-no-changes --no-restore
dotnet run -c Release --no-build --project src/HttpRetry.Runner -- list
dotnet run -c Release --no-build --project src/HttpRetry.Runner -- matrix --iterations 5
dotnet run -c Release --no-build --project src/HttpRetry.Runner -- research --iterations 5
dotnet run -c Release --no-build --project src/HttpRetry.Runner -- expect --iterations 5
```

Отдельные условия можно проверить из корня репозитория.

```sh
dotnet run --project src/HttpRetry.Runner -- run --method GET --content none --fault close-before-headers --iterations 5
dotnet run --project src/HttpRetry.Runner -- run --method GET --content empty --length explicit --fault close-before-headers --iterations 5
dotnet run --project src/HttpRetry.Runner -- run --method PUT --content data --timeout-ms 3000 --fault close-after-body-part
dotnet run --project src/HttpRetry.Runner -- run --fault keep-alive-then-close --calls 2
```

Параметры и диапазоны выводит `--help`. По умолчанию используются GET, отсутствие контента, автоматическое определение длины, `success200` и 5000 мс. Вариант `empty` создаёт пустой `ByteArrayContent`, а `data` передаёт четыре синтетических байта. Явная длина требует объекта контента и совпадает с его размером. В автоматическом режиме заголовки выбирает транспорт.

Команда `matrix` запускает T01–T12, а `research` — A01–A14, B01–B09 и C01–C04. Команда `expect` запускает E01–E19. Каждый запуск проходит в новом дочернем процессе, по умолчанию пять запусков на строку. Команда `run` выполняет повторы в текущем процессе, по умолчанию один запуск. Допускается от 1 до 100 итераций. В каждой создаются новые сервер и клиент. Параметр `--calls` повторно использует клиент внутри итерации. По умолчанию вызовов два для `keep-alive-then-close` и один для остальных режимов.

## Как читать результаты

Первая строка содержит каталог внутри `results/`. Для каждой серии создаётся JSON с полями `Environment`, `Scenario` и `Trials`. Число полных запросов на сервере показывает `Complete`. Сопоставьте его с `SendAsync`, `RequestStart`, `RequestHeadersStart`, `Tcp` и `Started`. В серии E сравните `HeaderBlocks`, `Complete` и `BodyBytes`. Архив проверяет `pwsh -File scripts/check-expect.ps1`. Подробности находятся в `Events`, `Connections` и `Outcomes`. Код выхода 0 допускает измеренные ошибки HTTP, 1 означает ошибку выполнения или ввода, 2 указывает на сомнительные измерения или недоступность настройки сброса.

Поддерживаются только `IPv4 loopback`, открытый `HTTP/1.1` и ограниченный фрейминг с известной длиной. Флаги TCP не проверяются. См. [протокол](docs/protocol.md), [архитектуру](docs/architecture.md), [ограничения](docs/limitations.md), [историческую серию](experiments/HTTP-RETRY-001/README.md) и [исходную матрицу](experiments/HTTP-RETRY-002/README.md).

## Соединения и повторы

В [HTTP-RETRY-004B](experiments/HTTP-RETRY-004B/README.md) сравниваются новый и прогретый пул HTTP/1.1. В P09 клиент заменил закрытое соединение до отправки заголовков. Сервер получил один зачётный GET. В P06 сервер прочитал этот GET на прогретом соединении и ещё трижды на новых. Оба результата воспроизвелись в пяти процессах на .NET 10.0.16 под Windows.

```powershell
dotnet run -c Release --project src/HttpRetry.Runner -- connections --iterations 5
dotnet run -c Release --project src/HttpRetry.Runner -- abortive --iterations 5
./scripts/check-connections.ps1
./scripts/check-connections.ps1 -Directory experiments/HTTP-RETRY-004B/supplemental -Abortive
```

Скрипт по умолчанию проверяет архив. Для новых данных передайте каталог из вывода CLI через `-Directory`.

## Сравнение версий .NET

[HTTP-RETRY-004C](experiments/HTTP-RETRY-004C/README.md) охватывает 480 запусков на Windows x64 и в Docker Linux x64 с .NET 8, 9 и 10. [HTTP-RETRY-006](experiments/HTTP-RETRY-006/README.md) добавляет 160 запусков на .NET 11.0.0. [Общая матрица](experiments/HTTP-RETRY-006/comparison.md) содержит 640 наблюдений по 16 сценариям. [Матрица](experiments/HTTP-RETRY-004C/version-comparison.md) разделяет попытки отправки, доставку и изменения состояния.

```powershell
dotnet build src/HttpRetry.Runner -c Release -p:ResearchFramework=net10.0 -p:UseAppHost=false
dotnet --fx-version 10.0.16 src/HttpRetry.Runner/bin/Release/net10.0/HttpRetry.Runner.dll compare --runtime 10.0.16 --case V04 --iterations 5
./scripts/check-comparison.ps1 -ExpectedConfigurations 6
```

Последняя команда проверяет архив 004C. Для сверки 004C и 006 выполните `pwsh -File scripts/check-006.ps1`. Для нового запуска укажите `-Directory` из вывода CLI и `-Case V04` вместо `-ExpectedConfigurations 6`. [Перенос на Linux](experiments/HTTP-RETRY-004C/platform-comparison.md).
