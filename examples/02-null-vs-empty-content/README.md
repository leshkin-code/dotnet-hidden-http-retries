# POST без объекта и с пустым телом

Из корня репозитория с SDK .NET 10 выполните

```sh
dotnet run -c Release --project examples/02-null-vs-empty-content
```

Для каждого варианта создаются новый сервер и клиент. Сравните lengths с complete. В A05/A06 у обоих POST длина 0, а доставок 4 и 1. Не меняйте контракт API ради подавления повтора.

Используется только локальная библиотека FaultServer, без Runner и внешних адресов. Кратность зависит от runtime. Данные синтетические. [Материалы исследования](../../experiments/HTTP-RETRY-003/content-analysis.md) · [Код](Program.cs).
