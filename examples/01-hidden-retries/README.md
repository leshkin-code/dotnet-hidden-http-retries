# Один вызов GET

Из корня репозитория с SDK .NET 10 выполните

```sh
dotnet run -c Release --project examples/01-hidden-retries
```

`SendAsync` вызывается один раз. Сервер читает полный GET и закрывает соединение до ответа. Сравните calls, tcp и complete. В T02 было четыре доставки. Исключение здесь ожидаемо.

Используется только локальная библиотека FaultServer, без Runner и внешних адресов. Кратность зависит от runtime. Данные синтетические. [Материалы исследования](../../experiments/HTTP-RETRY-002/raw/T02.json) · [Код](Program.cs).
