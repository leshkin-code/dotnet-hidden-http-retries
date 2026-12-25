# Таблицы для публикации

## Архивы по этапам

[Индекс и методика](../research-summary.md) · [Проверка строк](../../scripts/check-publication-tables.ps1). Включены прогревы. Прочерк означает отсутствие измерения. В последних двух столбцах сумма только по сценариям со счётчиком.

| Этап | Процессы | SendAsync | Прогревы | TCP | Попытки заголовков | Блоки | Полные | Изменения | Дубликаты |
|---|---:|---:|---:|---:|---:|---:|---:|---:|---:|
| 002 | 60 | 60 | 0 | 120 | 120 | 120 | 120 | — | — |
| 003 | 135 | 135 | 0 | 255 | 255 | 255 | 255 | 35 | 30 |
| 004A | 95 | 95 | 0 | 130 | 130 | 130 | 85 | — | — |
| 004B | 130 | 205 | 75 | 325 | 370 | 360 | 355 | — | — |
| 004B-X | 45 | 65 | 20 | 55 | 65 | 60 | 60 | — | — |
| 004C | 480 | 540 | 60 | 1170 | 1200 | 1200 | 1050 | 150 | 180 |
| 006 | 160 | 180 | 20 | 390 | 400 | 400 | 350 | 50 | 60 |
| JSON | 1105 | 1280 | 175 | 2445 | 2540 | 2525 | 2275 | 235 | 270 |

Дополнительно [001](../../experiments/HTTP-RETRY-001/README.md) сообщает 80 процессов, 110 TCP и 110 полных сообщений. В сумме 1185 процессов, 2555 TCP и 2385 полных сообщений. Другие показатели для 001 не достраиваем.

## Один зачётный вызов в 004C и 006

Источники — [480 строк 004C](../../experiments/HTTP-RETRY-004C/summary.csv) и [160 строк 006](../../experiments/HTTP-RETRY-006/summary.csv). Каждая строка ниже совпала 40 раз (8 сред × 5). Только TCP включает прогрев в V12 и V13. Байт — прочитано тела. NOT AVAILABLE означает отсутствие значения. [Планы](../../experiments/HTTP-RETRY-004C/protocol.md) · [версии и платформы](../../experiments/HTTP-RETRY-006/comparison.md).

| ID | Попытки | Блоки | Полные | TCP | Байт | Итог | SocketErrorCode | Изменения | Дубликаты |
|---|---:|---:|---:|---:|---:|---|---|---:|---:|
| V01 | 1 | 1 | 1 | 1 | 0 | 200 | NOT AVAILABLE | NOT AVAILABLE | NOT AVAILABLE |
| V02 | 4 | 4 | 4 | 4 | 0 | ResponseEnded | NOT AVAILABLE | NOT AVAILABLE | NOT AVAILABLE |
| V03 | 1 | 1 | 1 | 1 | 0 | ResponseEnded | NOT AVAILABLE | NOT AVAILABLE | NOT AVAILABLE |
| V04 | 4 | 4 | 4 | 4 | 0 | ResponseEnded | NOT AVAILABLE | NOT AVAILABLE | NOT AVAILABLE |
| V05 | 1 | 1 | 1 | 1 | 0 | ResponseEnded | NOT AVAILABLE | NOT AVAILABLE | NOT AVAILABLE |
| V06 | 1 | 1 | 1 | 1 | 4 | ResponseEnded | NOT AVAILABLE | NOT AVAILABLE | NOT AVAILABLE |
| V07 | 1 | 1 | 1 | 1 | 0 | ResponseEnded | NOT AVAILABLE | NOT AVAILABLE | NOT AVAILABLE |
| V08 | 1 | 1 | 1 | 1 | 0 | 503 | NOT AVAILABLE | NOT AVAILABLE | NOT AVAILABLE |
| V09 | 4 | 4 | 0 | 4 | 0 | ResponseEnded | NOT AVAILABLE | NOT AVAILABLE | NOT AVAILABLE |
| V10 | 4 | 4 | 4 | 4 | 0 | ResponseEnded | NOT AVAILABLE | NOT AVAILABLE | NOT AVAILABLE |
| V11 | 2 | 2 | 1 | 2 | 4 | 200 | NOT AVAILABLE | NOT AVAILABLE | NOT AVAILABLE |
| V12 | 1 | 1 | 1 | 2 | 0 | 200 | NOT AVAILABLE | NOT AVAILABLE | NOT AVAILABLE |
| V13 | 4 | 4 | 4 | 4 | 0 | ResponseEnded | NOT AVAILABLE | NOT AVAILABLE | NOT AVAILABLE |
| V14 | 1 | 1 | 1 | 1 | 0 | Unknown | ConnectionReset | NOT AVAILABLE | NOT AVAILABLE |
| V15 | 4 | 4 | 4 | 4 | 0 | ResponseEnded | NOT AVAILABLE | 4 | 3 |
| V16 | 4 | 4 | 4 | 4 | 0 | ResponseEnded | NOT AVAILABLE | 1 | 3 |
