# A · Свежие соединения

**EXPERIMENTALLY CONFIRMED.** За строкой стоят пять новых процессов, совпали счётчики и исход. Числа за один процесс. Попытки — RequestHeadersStart, блоки — разобранные заголовки сервера. None обозначает null, Empty — пустой ByteArrayContent, Data — четыре синтетических байта. Reset в этой таблице означает нулевой linger с последующим TcpClient.Dispose.

| ID | Запрос | Действие | TCP | Попытки | Блоки | Полные | Итог |
|---|---|---|---:|---:|---:|---:|---|
| [N01](raw/N01.json) | GET None | Success | 1 | 1 | 1 | 1 | 200 |
| [N02](raw/N02.json) | GET None | FullClose | 4 | 4 | 4 | 4 | ResponseEnded |
| [N03](raw/N03.json) | GET None | FullReset | 4 | 4 | 4 | 4 | ResponseEnded |
| [N04](raw/N04.json) | GET Empty | FullClose | 1 | 1 | 1 | 1 | ResponseEnded |
| [N05](raw/N05.json) | GET Empty | FullReset | 1 | 1 | 1 | 1 | ResponseEnded |
| [N06](raw/N06.json) | POST None | FullClose | 4 | 4 | 4 | 4 | ResponseEnded |
| [N07](raw/N07.json) | POST None | FullReset | 4 | 4 | 4 | 4 | ResponseEnded |
| [N08](raw/N08.json) | POST Data | FullClose | 1 | 1 | 1 | 1 | ResponseEnded |
| [N09](raw/N09.json) | POST Data | FullReset | 1 | 1 | 1 | 1 | ResponseEnded |
| [N10](raw/N10.json) | GET None | BeforeClose | 1 | 1 | 0 | 0 | ConnectionAborted |
| [N11](raw/N11.json) | GET None | BeforeReset | 1 | 1 | 0 | 0 | ConnectionAborted |

55 вызовов, 115 соединений, 115 попыток заголовков, 105 полных запросов. В N02/N03 и N06/N07 сервер зарегистрировал один и тот же идентификатор measured на четырёх соединениях внутри каждого процесса. Прогрев не требовался. В N04/N05 и N08/N09 сервер получил по одному запросу. Сравнение N06/N08 отделяет POST без объекта от POST с телом, N02/N04 — GET без объекта от GET с пустым объектом.

N10 и N11 закрывают соединение до чтения стартовой строки. В каждом вызове наблюдались завершившаяся запись 65 байтов и ошибка чтения HttpRequestException(Unknown) → IOException → SocketException(ConnectionAborted). Ноль зарегистрированных сообщений означает отсутствие наблюдения на стороне парсера. Это не оценка числа байтов в сетевом стеке.

Сходство N02/N03 потребовало [отдельной проверки порядка закрытия](tcp-termination-analysis.md). При прямом Socket.Close(0) в XN03 клиент получил ConnectionReset вместо EOF, а сервер увидел один полный запрос.
