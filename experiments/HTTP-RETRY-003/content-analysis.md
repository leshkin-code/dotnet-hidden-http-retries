# A · Один и тот же POST, разное число доставок

**EXPERIMENTALLY CONFIRMED.** Числа за один вызов. Во всех строках пять из пяти результатов совпали. Каждая доставка соответствует отдельному соединению и событию `RequestHeadersStart`. Все завершились `ResponseEnded`. Сервер прочитал полный запрос, записал ноль байтов и вызвал `Shutdown(Send)`. `Transfer-Encoding` отсутствовал.

| ID | Метод | Объект | Длина задана | Content-Length | Доставки |
|---|---|---|---|---:|---:|
| A01 | GET | null | Auto | — | 4 |
| A02 | GET | empty | Auto | 0 | 1 |
| A03 | GET | empty | Explicit | 0 | 1 |
| A04 | GET | data | Auto | 4 | 1 |
| A05 | POST | null | Auto | 0 | 4 |
| A06 | POST | empty | Auto | 0 | 1 |
| A07 | POST | empty | Explicit | 0 | 1 |
| A08 | POST | data | Auto | 4 | 1 |
| A09 | PUT | null | Auto | 0 | 4 |
| A10 | PUT | empty | Auto | 0 | 1 |
| A11 | DELETE | null | Auto | — | 4 |
| A12 | DELETE | empty | Auto | 0 | 1 |
| A13 | HEAD | null | Auto | — | 4 |
| A14 | HEAD | empty | Auto | 0 | 1 |

Прочерк означает отсутствие заголовка. `empty` и `data` — `ByteArrayContent` длиной 0 и 4. В A05 нет событий отправки контента. В A06 и A07 зарегистрированы `RequestContentStart` и `RequestContentStop` со значением длины 0 на выходе.

## Сравнение байтов

Сервер берёт всю прочитанную стартовую строку, заголовки с исходным регистром и порядком, разделитель и тело. Обратимое преобразование Latin-1 заменяет только номер порта в строке Host на `<port>`. Сравниваем SHA-256 результата. Это сравнение HTTP-байтов после одной нормализации, без TCP-заголовков. Динамические порты исходных сообщений могут различаться.

Для всех 30 доставок [A05](raw/A05.json), [A06](raw/A06.json) и [A07](raw/A07.json) хеш один — `344CBFE461E1C98AAAB2E3582B2B30ADBFA28DDA1D6C7ABE940127AF513624A6`. Для [A09](raw/A09.json) и [A10](raw/A10.json) также совпал — `3A4143118C04AE69D789A64E28DAC289925712B03944F1BF90CFBC6E1FD132CE`.

**CONSISTENT.** Отличие находится в состоянии клиента. При неизменных методе и нулевой длине наличие объекта меняет исход проверки [начального EOF](https://github.com/dotnet/runtime/blob/e90aefe1c96f1632dd6892fb72fc179ef60d64a6/src/libraries/System.Net.Http/src/System/Net/Http/SocketsHttpHandler/HttpConnection.cs#L650-L661). Выбор между Auto и Explicit для пустого объекта не изменил результат.
