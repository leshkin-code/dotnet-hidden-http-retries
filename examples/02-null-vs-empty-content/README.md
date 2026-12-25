# POST без объекта и с пустым телом

Из корня репозитория с SDK .NET 10 выполните

```sh
dotnet run -c Release --project examples/02-null-vs-empty-content
```

Для каждого варианта создаются новый сервер и клиент. Сравните lengths с complete. В A05/A06 у обоих POST длина 0, а доставок 4 и 1. Не меняйте контракт API ради подавления повтора.

Используется только локальная библиотека FaultServer, без Runner и внешних адресов. Кратность зависит от runtime. Для .NET 11 используйте [сборку с профилем 11](../../experiments/HTTP-RETRY-006/reproduction.md), затем `dotnet --fx-version 11.0.0 examples/02-null-vs-empty-content/bin/Release/net11.0/Example02.dll` из корня.

Данные синтетические. [Материалы исследования](../../experiments/HTTP-RETRY-003/content-analysis.md) · [Код](Program.cs).
