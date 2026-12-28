# Дополнение к [dotnet/runtime#86714](https://github.com/dotnet/runtime/issues/86714)

> Репозиторий приватный. Ничего не опубликовано. Перед отправкой комментария перечитать обсуждение, проверить обе ссылки на коммит без авторизации и убрать заголовок и примечание. Локальные файлы — [repro](repro/README.md), [V01–V16](../HTTP-RETRY-006/comparison.md).

---

Я заметил неожиданные повторы в клиенте S3 при нулевом числе повторов SDK. Воспроизвёл их с HttpClient и TcpListener на loopback. **Даже без Expect: 100-continue сервер четыре раза выполнил операцию по полному POST.** Замена только Content с null на пустой ByteArrayContent сократила число выполнений до одного. Оба вызова завершились ошибкой.

В [автономном примере](https://github.com/leshkin-code/dotnet-hidden-http-retries/tree/076bf9e3967103e3b2b0a3b4e40e48e9457eac33/experiments/HTTP-RETRY-UPSTREAM-001/repro) для каждого варианта используется новый пул, HTTP/1.1 и один SendAsync без прокси, перенаправлений, AWS SDK и прикладных повторов. Каждый полный POST увеличивает счётчик перед Shutdown(Send) без байтов ответа. Команды из каталога repro с SDK 11.0.100 и runtime 11.0.0

```sh
dotnet build -c Release
dotnet --fx-version 11.0.0 bin/Release/net11.0/Repro.dll
```

Результаты совпали на Windows x64 и Linux x64 в Docker

| Content | SendAsync | Полные POST | Изменения | Клиент |
|---|---:|---:|---:|---|
| null | 1 | 4 | 4 | ResponseEnded |
| new ByteArrayContent([]) | 1 | 1 | 1 | ResponseEnded |

В отдельной [матрице](https://github.com/leshkin-code/dotnet-hidden-http-retries/blob/076bf9e3967103e3b2b0a3b4e40e48e9457eac33/experiments/HTTP-RETRY-006/comparison.md) V04/V05 дали 4 и 1 полный POST соответственно во всех пяти запусках каждого варианта на Windows (8.0.33, 9.0.23, 10.0.16, 11.0.0) и Docker Linux (8.0.31, 9.0.0, 10.0.16, 11.0.0). На 11.0.0 байты HTTP совпали после нормализации порта Host, включая Content-Length: 0. С Expect в V10 получены четыре полных пустых POST. Пустое содержимое служит только контролем. В V15/V16 четыре доставки вызвали четыре изменения без дедупликации и одно с ней.

На 11.0.0 [начальный EOF](https://github.com/dotnet/runtime/blob/deae2e32bf0e018e09d64597b7c59b62b73bb3ce/src/libraries/System.Net.Http/src/System/Net/Http/SocketsHttpHandler/HttpConnection.cs#L652-L664) и [классификация ошибки](https://github.com/dotnet/runtime/blob/deae2e32bf0e018e09d64597b7c59b62b73bb3ce/src/libraries/System.Net.Http/src/System/Net/Http/SocketsHttpHandler/HttpConnection.cs#L909-L945) позволяют [пулу](https://github.com/dotnet/runtime/blob/deae2e32bf0e018e09d64597b7c59b62b73bb3ce/src/libraries/System.Net.Http/src/System/Net/Http/SocketsHttpHandler/ConnectionPool/HttpConnectionPool.cs#L517-L538) сделать до [трёх дополнительных попыток](https://github.com/dotnet/runtime/blob/deae2e32bf0e018e09d64597b7c59b62b73bb3ce/src/libraries/System.Net.Http/src/System/Net/Http/SocketsHttpHandler/ConnectionPool/HttpConnectionPool.cs#L25-L30). Проверки метода на этом пути я не вижу.

[RFC 9110 §9.2.2](https://www.rfc-editor.org/rfc/rfc9110.html#section-9.2.2) рекомендует клиенту избегать автоматического повтора неидемпотентного метода, кроме случаев, когда известна идемпотентность семантики или известно, что запрос не был применён. Повторять неудачный автоматический повтор также не рекомендуется (SHOULD NOT). При EOF исход неизвестен. Я предпочёл бы передать эту неопределённость вызывающему коду, если повтор явно не разрешён. Понимаю риски совместимости и различаю выбраковку простаивающего соединения до отправки и повтор после отправки.

1. Охватывает ли это обсуждение случай null и планируется ли исправление?
2. Входит ли различие между null и пустым содержимым в поддерживаемый контракт?
3. Есть ли поддерживаемый способ запретить неоднозначные повторы HTTP/1.1? Если нет, можно ли рассмотреть отказ от них для отдельного запроса или документировать ограничения?
