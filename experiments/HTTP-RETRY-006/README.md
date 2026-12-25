# HTTP-RETRY-006 · .NET 11.0.0 на Windows и в Docker Linux

**EXPERIMENTALLY CONFIRMED**. На каждой платформе один POST без объекта HttpContent при закрытии до ответа поступал четыре раза. Пустой ByteArrayContent без Expect дал одну доставку. В [V04 и V05](comparison.md) все 50 полученных сообщений имели Content-Length 0 и общий SHA-256 после [нормализации порта Host](../HTTP-RETRY-003/content-analysis.md) — `344CBFE461E1C98AAAB2E3582B2B30ADBFA28DDA1D6C7ABE940127AF513624A6`. Ни один из 16 сценариев не показал расхождений с 004C по сравниваемым полям.

[Протокол](protocol.md) · [Матрица восьми сред](comparison.md) · [CSV](summary.csv) · [Windows JSON](raw/windows/net11/) · [Linux JSON](raw/linux/net11/) · [Воспроизведение](reproduction.md) · [Автономный POST](../HTTP-RETRY-UPSTREAM-001/README.md).

## Объём

25 декабря 2026 года по часам машины. SHA-256 исходных байтов протокола до запуска `9B722B485FE1A0C28F14B9A7036A107080CB68835FB16F5AE706860C70DC2507`. Основа — 71b598e, исходные планы, обработчики и транспорт без правок. Пять отдельных процессов на строку и среду.

### Проверка протокола

В исходном файле 2369 байт UTF-8 без BOM. Семь внутренних переносов — LF, последний — CRLF. При полной нормализации исчезает один байт CR перед конечным LF. Получаются 2368 байт и SHA-256 `ED2AF0773DE17CE820C07EF165029A8C746B6783FEE4691D53D5B5CFF520BA53`. Прежняя подпись «при LF» ошибочно относила хеш исходного файла к нормализованному тексту. Исторический хеш выше сохранён. Для этого пути [атрибут Git](../../.gitattributes) отключает преобразование переносов.

В PowerShell 7.2+ из корня первая команда хеширования проверяет оригинал, вторая вычисляет контрольное значение в памяти.

```powershell
$p = Resolve-Path experiments/HTTP-RETRY-006/protocol.md
(Get-FileHash $p -Algorithm SHA256).Hash
$text = [IO.File]::ReadAllText($p).ReplaceLineEndings("`n")
[Convert]::ToHexString([Security.Cryptography.SHA256]::HashData([Text.Encoding]::UTF8.GetBytes($text)))
```

| Показатель | Windows x64 | Docker Linux x64 | Сумма |
|---|---:|---:|---:|
| Процессы | 80 | 80 | 160 |
| Вызовы SendAsync / RequestStart с прогревом | 90 | 90 | 180 |
| Прогревы | 10 | 10 | 20 |
| TCP | 195 | 195 | 390 |
| RequestHeadersStart с прогревом | 200 | 200 | 400 |
| Блоки с прогревом | 200 | 200 | 400 |
| Полные с прогревом | 175 | 175 | 350 |
| Полные без прогрева | 165 | 165 | 330 |
| Байты тел запросов | 40 | 40 | 80 |

## Привязка сборки

SDK 11.0.100, Release net11.0, без apphost. Microsoft.NETCore.App 11.0.0, System.Net.Http 11.0.0.0, FileVersion 11.0.26.53018. Информационная версия `11.0.0+297acf930fb0f5c07fd4e51d78e521b4ad2e5d1f`. [Манифест сборки](https://github.com/dotnet/dotnet/blob/297acf930fb0f5c07fd4e51d78e521b4ad2e5d1f/src/source-manifest.json) указывает на [dotnet/runtime deae2e32bf0e018e09d64597b7c59b62b73bb3ce](https://github.com/dotnet/runtime/commit/deae2e32bf0e018e09d64597b7c59b62b73bb3ce), совпадающий с тегом v11.0.0. Проверены [хеши семи исходных файлов](../HTTP-RETRY-004C/environments/source-hashes.csv) из 004C. [Карта строк кода](../HTTP-RETRY-004C/source-references.md).

[Windows 10.0.26300](environments/windows-net11.json) и [Ubuntu 24.04.5 LTS в Docker](environments/linux-net11.json) используют один Runner с одинаковым SHA-256. Хеши платформенных DLL System.Net.Http различаются. Поля каждой записи Worker проверены в пределах серии. Linux использует только runtime из переносимого архива. BuildSdk обозначает SDK сборки на Windows.

**SOURCE CONFIRMED**. [При начальном EOF](https://github.com/dotnet/runtime/blob/deae2e32bf0e018e09d64597b7c59b62b73bb3ce/src/libraries/System.Net.Http/src/System/Net/Http/SocketsHttpHandler/HttpConnection.cs#L652-L664) имеет значение объект контента и состояние ожидания отправки, [пул ограничивает](https://github.com/dotnet/runtime/blob/deae2e32bf0e018e09d64597b7c59b62b73bb3ce/src/libraries/System.Net.Http/src/System/Net/Http/SocketsHttpHandler/ConnectionPool/HttpConnectionPool.cs#L517-L538) число дополнительных попыток в этой ветви. Данные согласуются с этим механизмом. Они не устанавливают публичный контракт и не показывают поведение других патчей 11, нативной Mint, TLS, HTTP/2 или HTTP/3. Флаги FIN/RST не измерялись.

## Проверки и отклонения

На Windows пройдено по 50 тестов net8.0, net9.0, net10.0 и net11.0. На 10 и 11 пройдены все пять примеров. Отдельно проверена [английская демонстрация](../HTTP-RETRY-UPSTREAM-001/repro/README.md) на обеих ОС и собрана в изоляции вне репозитория. Тестовые запуски не включены в 160. Полный набор xUnit в Linux не запускался.

Форматирование из корня проверено SDK 10. При обращении к корневому решению из переносимого SDK 11 инструмент format выбрал корневой global.json с SDK 10 и не загрузил решение. Проверка SDK 11 прошла на отдельной копии тех же исходников решения с профилем scripts/net11/global.json, а также на самом автономном проекте. Методику эксперимента из-за этого не меняли.
