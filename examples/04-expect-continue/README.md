# Ожидание 100 Continue

Из корня репозитория с SDK .NET 10 выполните

```sh
dotnet run -c Release --project examples/04-expect-continue
```

POST объявляет четыре байта. HeadersClose закрывает соединение сразу после заголовков. RetrySuccess на следующей попытке выдаёт 100, читает тело и отвечает 200. Сравните blocks, complete и bytes. Успех второй части зависит от поведения runtime.

Используется только локальная библиотека FaultServer, без Runner и внешних адресов. Кратность зависит от runtime. Данные синтетические. [Материалы исследования](../../experiments/HTTP-RETRY-004A/expect-analysis.md) · [Код](Program.cs).
