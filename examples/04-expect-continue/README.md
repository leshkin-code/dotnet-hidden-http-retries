# Ожидание 100 Continue

Из корня репозитория с SDK .NET 10 выполните

```sh
dotnet run -c Release --project examples/04-expect-continue
```

POST объявляет четыре байта. HeadersClose закрывает соединение сразу после заголовков. RetrySuccess на следующей попытке выдаёт 100, читает тело и отвечает 200. Сравните blocks, complete и bytes. Успех второй части зависит от поведения runtime.

Используется только локальная библиотека FaultServer, без Runner и внешних адресов. Кратность зависит от runtime. Для .NET 11 используйте [сборку с профилем 11](../../experiments/HTTP-RETRY-006/reproduction.md), затем `dotnet --fx-version 11.0.0 examples/04-expect-continue/bin/Release/net11.0/Example04.dll` из корня.

Данные синтетические. [Материалы исследования](../../experiments/HTTP-RETRY-004A/expect-analysis.md) · [Код](Program.cs).
