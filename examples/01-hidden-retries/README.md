# Один вызов GET

Из корня репозитория с SDK .NET 10 выполните

```sh
dotnet run -c Release --project examples/01-hidden-retries
```

`SendAsync` вызывается один раз. Сервер читает полный GET и закрывает соединение до ответа. Сравните calls, tcp и complete. В T02 было четыре доставки. Исключение здесь ожидаемо.

Используется только локальная библиотека FaultServer, без Runner и внешних адресов. Кратность зависит от runtime. Для .NET 11 используйте [сборку с профилем 11](../../experiments/HTTP-RETRY-006/reproduction.md), затем `dotnet --fx-version 11.0.0 examples/01-hidden-retries/bin/Release/net11.0/Example01.dll` из корня.

Данные синтетические. [Материалы исследования](../../experiments/HTTP-RETRY-002/raw/T02.json) · [Код](Program.cs).
