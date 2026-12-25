# Два поступления одной операции

Из корня репозитория с SDK .NET 10 выполните

```sh
dotnet run -c Release --project examples/05-operation-deduplication
```

Приложение само запускает Minimal API на случайном порту IPv4 loopback, отправляет по два явных POST на каждый маршрут и останавливается. Это управляемый повтор доставки, внутренние повторы здесь не нужны. В plain значения 1 и 2. В guarded возвращается одна сохранённая квитанция со значением 1. Контрольный третий POST с другой суммой даёт 409 и не меняет счётчик. Нужен ASP.NET Core соответствующей версии из SDK. Один синтетический клиент, состояние в памяти теряется при перезапуске. [Проектирование устойчивой обработки](../../docs/idempotency-guide.md).

Для .NET 11 используйте [сборку с профилем 11](../../experiments/HTTP-RETRY-006/reproduction.md), затем `dotnet --fx-version 11.0.0 examples/05-operation-deduplication/bin/Release/net11.0/Example05.dll` из корня.

Данные синтетические. [Материалы исследования](../../experiments/HTTP-RETRY-003/side-effects-analysis.md) · [Код](Program.cs).
