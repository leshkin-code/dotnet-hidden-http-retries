# Заметки для статьи

## Наблюдение

Начать с двух POST. Приложение вызывает SendAsync по одному разу, сервер в обоих случаях читает Content-Length 0. После нормализации порта совпадает весь HTTP-запрос. В A05 пришло четыре POST, в A06 один. В C01 все четыре изменили состояние, хотя клиент увидел ошибку. В C04 при том же исходе сохранилось одно изменение.

## Минимальный пример

Фрагмент для консольного проекта с ссылкой на `HttpRetry.FaultServer`. Для второго запуска замените null на `new ByteArrayContent([])`. Переменная сервера существует до конца блока, счётчик читается после остановки обработчиков.

```csharp
using HttpRetry.FaultServer;

var server = new Server(Fault.CloseBeforeHeaders);
await using (server)
{
    using var client = new HttpClient(new SocketsHttpHandler
    {
        UseProxy = false, AllowAutoRedirect = false
    }) { Timeout = TimeSpan.FromSeconds(5) };
    using var request = new HttpRequestMessage(HttpMethod.Post, server.Address)
    {
        Version = System.Net.HttpVersion.Version11,
        VersionPolicy = HttpVersionPolicy.RequestVersionExact,
        Content = null
    };
    try { using var response = await client.SendAsync(request); }
    catch (HttpRequestException e) { Console.WriteLine(e.HttpRequestError); }
}
Console.WriteLine(server.Connections.Sum(c => c.Requests.Count));
```

## Фрагменты исходников

- [HttpConnection.SendAsync](https://github.com/dotnet/runtime/blob/e90aefe1c96f1632dd6892fb72fc179ef60d64a6/src/libraries/System.Net.Http/src/System/Net/Http/SocketsHttpHandler/HttpConnection.cs#L650-L661) — `request.Content is null || allowExpect100ToContinue is not null`. Условие проверяется только при пустом буфере первоначального чтения. Для Expect действует дополнительная проверка в [catch](https://github.com/dotnet/runtime/blob/e90aefe1c96f1632dd6892fb72fc179ef60d64a6/src/libraries/System.Net.Http/src/System/Net/Http/SocketsHttpHandler/HttpConnection.cs#L844-L855).
- [HttpConnectionPool](https://github.com/dotnet/runtime/blob/e90aefe1c96f1632dd6892fb72fc179ef60d64a6/src/libraries/System.Net.Http/src/System/Net/Http/SocketsHttpHandler/ConnectionPool/HttpConnectionPool.cs#L23-L28) — `private const int MaxConnectionFailureRetries = 3;`. [Счётчик](https://github.com/dotnet/runtime/blob/e90aefe1c96f1632dd6892fb72fc179ef60d64a6/src/libraries/System.Net.Http/src/System/Net/Http/SocketsHttpHandler/ConnectionPool/HttpConnectionPool.cs#L498-L519) ограничивает дополнительные попытки. Первая отправка предшествует первому увеличению счётчика.

© .NET Foundation and Contributors, [MIT](https://github.com/dotnet/runtime/blob/e90aefe1c96f1632dd6892fb72fc179ef60d64a6/LICENSE.TXT). При публикации сохранить атрибуцию и условия лицензии.

## Что легко перепутать

Один RequestStart не доказывает одну доставку. Одинаковая категория ResponseEnded не указывает, разрешил ли транспорт повтор. Один прочитанный байт H в B02 уже изменил поведение, хотя ResponseHeadersStart ещё отсутствовал. Полный 503 из T05 сам по себе эту ветвь не запускал.

Пустой объект — исследовательский контроль, его нельзя рекомендовать как гарантированный выключатель повторов. Важнее определить, как сервер узнаёт уже выполненную операцию после потери ответа. Ограничить выводы конкретной сборкой, HTTP/1.1 без Expect, одной ОС и измеренным видом EOF.
