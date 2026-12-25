# Сводка и маршрут воспроизведения

**Главное наблюдение.** Без пользовательского цикла один POST без объекта HttpContent при закрытии до ответа поступал полностью четыре раза. Пустой ByteArrayContent при таком же Content-Length 0 без Expect дал одну доставку. Ветвь Expect позволяет дополнительные попытки даже при наличии контента. Для приложения решающее измерение — сколько изменений зафиксировано по одному идентификатору операции.

## Где искать данные

В отчёте каждого этапа приведены условия, результаты и команды. Сначала выполните [быстрый старт](../README.md). Для новых серий вызовите `dotnet run -c Release --no-build --project src/HttpRetry.Runner -- КОМАНДА --iterations 5`. Исторические результаты уже приложены.

| Этап | Сценарии и команда | План и данные | Реализация и границы |
|---|---|---|---|
| [001](../experiments/HTTP-RETRY-001/README.md) | 4 клиента × 4 условия, исторический отчёт | Архив и первичные файлы не включены | Windows, 10.0.16 Debug, ответ HTTP/1.0. Только исходное наблюдение |
| [002](../experiments/HTTP-RETRY-002/README.md) | T01–T12, matrix | [План](../experiments/HTTP-RETRY-002/protocol.md) · [JSON](../experiments/HTTP-RETRY-002/raw/) | Методы, тело и отказы. Механизм уточнён в 003 |
| [003](../experiments/HTTP-RETRY-003/README.md) | A01–A14, B01–B09, C01–C04, research | [План](../experiments/HTTP-RETRY-003/protocol.md) · [JSON](../experiments/HTTP-RETRY-003/raw/) | [Код](../experiments/HTTP-RETRY-003/source-references.md), первый байт, эффекты |
| [004A](../experiments/HTTP-RETRY-004A/README.md) | E01–E19, expect | [План](../experiments/HTTP-RETRY-004A/protocol.md) · [JSON](../experiments/HTTP-RETRY-004A/raw/) | [Код](../experiments/HTTP-RETRY-004A/source-references.md), ожидание тела |
| [004B](../experiments/HTTP-RETRY-004B/README.md) | N01–N11, P01–P12, D01–D03, connections | [План](../experiments/HTTP-RETRY-004B/protocol.md) · [JSON](../experiments/HTTP-RETRY-004B/raw/) | [Код](../experiments/HTTP-RETRY-004B/source-references.md), прогрев и замена |
| 004B-X | 9 вариантов X, abortive | [Дополнение](../experiments/HTTP-RETRY-004B/supplement-protocol.md) · [JSON](../experiments/HTTP-RETRY-004B/supplemental/) | [Закрытие сокета](../experiments/HTTP-RETRY-004B/tcp-termination-analysis.md) |
| [004C](../experiments/HTTP-RETRY-004C/README.md) | V01–V16, compare с обязательным --runtime | [План](../experiments/HTTP-RETRY-004C/protocol.md) · [JSON](../experiments/HTTP-RETRY-004C/raw/) · [CSV](../experiments/HTTP-RETRY-004C/summary.csv) | [Код](../experiments/HTTP-RETRY-004C/source-references.md) · [Перенос на Linux](../experiments/HTTP-RETRY-004C/platform-comparison.md) |

## Как получился итог

[Пересчёт по этапам](publications/evidence-tables.md) даёт 945 процессов в 189 файлах по пять Trials, включая дополнительную серию X. С 80 процессами по отчёту 001 получается 1025. Примеры, проверки сборки и пробы сюда не входят. Суммарные 2165 принятых соединений и 2035 полных сообщений включают сообщённые в 001 величины. Для прочих показателей итог ограничен 002–004C.

В этих 945 процессах было 1100 вызовов, включая 155 прогревов, 2140 RequestHeadersStart, 2125 блоков и 1925 полных сообщений. В 002/003 поля HeaderBlocks ещё нет. Блоки реконструированы по полностью прочитанным сообщениям, поскольку в этих сценариях сервер дочитывал запрос до действия и Started совпадает с Complete. Отдельной инструментальной проверки заголовков в этих версиях нет. Разница 15 между попытками и блоками относится к N10/N11/XN11 до разбора. Изменения и дубликаты измерялись только в C01–C04 и V15/V16. В сумме 185 изменений и 210 обнаруженных повторных идентификаторов. Дубликат мог быть исполнен.

## Границы

002–004B — Windows x64, 10.0.16 Release. В 004C — Windows 8.0.33, 9.0.23, 10.0.16 и Docker Linux 8.0.31, 9.0.0, 10.0.16 на x64. Патчи 8/9 различаются. Сравнение не изолирует влияние ОС. Нативная Linux Mint и runtime 11.0.0 экспериментально не проверены. Для 11 изучен только код. Контур стенда — loopback HTTP/1.1 exact. Пакеты FIN/RST, HTTP/2, HTTP/3 и TLS не исследованы. Нет основания гарантировать отключение повторной доставки через настройки пула, таймаут или форму тела. Демонстрация дедупликации не сохраняет состояние после остановки.

[Реестр утверждений](evidence-index.md) · [Уровни](retry-layers.md) · [Практическая диагностика](diagnostics-guide.md) · [Настройки](retry-control.md) · [Идемпотентность](idempotency-guide.md) · [Разбор заблуждений](myths-and-facts.md) · [Публикации](publications/README.md).
