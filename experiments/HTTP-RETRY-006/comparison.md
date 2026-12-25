# Матрица 004C + 006

По 5 независимых процессов на ячейку, всего 640. W — Windows, L — Linux x64 в Docker Desktop. W8/L8 — 8.0.33/8.0.31, W9/L9 — 9.0.23/9.0.0, W10/L10 — 10.0.16, W11/L11 — 11.0.0. В ячейках — полные сообщения на сервере за один зачётный SendAsync. Графа «Блоки» показывает разобранные зачётные заголовки. Во всех восьми конфигурациях по каждой строке их число совпало с числом зачётных RequestHeadersStart. Исход указан для зачётного вызова.

| Сценарий | W8 | L8 | W9 | L9 | W10 | L10 | W11 | L11 | Блоки | Исход |
|---|---:|---:|---:|---:|---:|---:|---:|---:|---:|---|
| V01 GET 200 | 1 | 1 | 1 | 1 | 1 | 1 | [1](raw/windows/net11/V01.json) | [1](raw/linux/net11/V01.json) | 1 | 200 |
| V02 GET null | 4 | 4 | 4 | 4 | 4 | 4 | [4](raw/windows/net11/V02.json) | [4](raw/linux/net11/V02.json) | 4 | ResponseEnded |
| V03 GET empty | 1 | 1 | 1 | 1 | 1 | 1 | [1](raw/windows/net11/V03.json) | [1](raw/linux/net11/V03.json) | 1 | ResponseEnded |
| V04 POST null | 4 | 4 | 4 | 4 | 4 | 4 | [4](raw/windows/net11/V04.json) | [4](raw/linux/net11/V04.json) | 4 | ResponseEnded |
| V05 POST empty | 1 | 1 | 1 | 1 | 1 | 1 | [1](raw/windows/net11/V05.json) | [1](raw/linux/net11/V05.json) | 1 | ResponseEnded |
| V06 POST data | 1 | 1 | 1 | 1 | 1 | 1 | [1](raw/windows/net11/V06.json) | [1](raw/linux/net11/V06.json) | 1 | ResponseEnded |
| V07 Первый байт H | 1 | 1 | 1 | 1 | 1 | 1 | [1](raw/windows/net11/V07.json) | [1](raw/linux/net11/V07.json) | 1 | ResponseEnded |
| V08 GET 503 | 1 | 1 | 1 | 1 | 1 | 1 | [1](raw/windows/net11/V08.json) | [1](raw/linux/net11/V08.json) | 1 | 503 |
| V09 Expect data | 0 | 0 | 0 | 0 | 0 | 0 | [0](raw/windows/net11/V09.json) | [0](raw/linux/net11/V09.json) | 4 | ResponseEnded |
| V10 Expect empty | 4 | 4 | 4 | 4 | 4 | 4 | [4](raw/windows/net11/V10.json) | [4](raw/linux/net11/V10.json) | 4 | ResponseEnded |
| V11 Expect, затем 200 | 1 | 1 | 1 | 1 | 1 | 1 | [1](raw/windows/net11/V11.json) | [1](raw/linux/net11/V11.json) | 2 | 200 |
| V12 Замена после простоя | 1 | 1 | 1 | 1 | 1 | 1 | [1](raw/windows/net11/V12.json) | [1](raw/linux/net11/V12.json) | 1 | 200 |
| V13 EOF на прогретом | 4 | 4 | 4 | 4 | 4 | 4 | [4](raw/windows/net11/V13.json) | [4](raw/linux/net11/V13.json) | 4 | ResponseEnded |
| V14 Socket.Close(0) | 1 | 1 | 1 | 1 | 1 | 1 | [1](raw/windows/net11/V14.json) | [1](raw/linux/net11/V14.json) | 1 | Unknown / ConnectionReset |
| V15 Счётчик | 4 | 4 | 4 | 4 | 4 | 4 | [4](raw/windows/net11/V15.json) | [4](raw/linux/net11/V15.json) | 4 | ResponseEnded |
| V16 Дедупликация | 4 | 4 | 4 | 4 | 4 | 4 | [4](raw/windows/net11/V16.json) | [4](raw/linux/net11/V16.json) | 4 | ResponseEnded |

[Данные 004C](../HTTP-RETRY-004C/summary.csv) · [Данные 006](summary.csv) · [Сводка с TCP, байтами и эффектами](../../docs/publications/evidence-tables.md) · [Скрипт сравнения](../../scripts/check-006.ps1).

## Расхождения и неполные сообщения

По всем 16 сценариям в каждой группе из 40 наблюдений получен один набор значений по 11 показателям протокола. Различий между 004C и 006 по этим показателям не выявлено. Идентификаторы, хеши разных бинарных сборок, ОС, отсчёты времени и порядок асинхронных событий этим выводом не охватываются.

- V09 на .NET 11 дал 40 блоков и ни одного полного POST за 10 запусков. В V11 ещё 10 первых блоков не сопровождались телом. Во второй попытке каждый раз прочитано 4 байта. Это объясняет разницу между 380 блоками и 330 полными зачётными сообщениями.
- V12 и V13 включают отдельный успешный прогрев. В V12 смена соединения предшествовала доставке. В V13 первая доставка произошла на прогретом соединении.
- V15 за 10 вызовов дал 40 изменений, V16 — 10. В каждом варианте зарегистрировано по 30 повторных предъявлений ключа. Хранение только в процессе.
- 30 зачётных исходов 200, 10 исходов 503, 110 ResponseEnded и 10 Unknown с вложенным ConnectionReset. Ещё 20 прогревов вернули 200. Эти ошибки клиента были результатами сценариев. Ошибок сбора, пропущенных, исключённых и невоспроизведённых строк нет.
