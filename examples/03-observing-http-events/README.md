# Наблюдение событий

Из корня репозитория с SDK .NET 10 выполните

```sh
dotnet run -c Release --project examples/03-observing-http-events
```

Класс HttpListenerEvents можно перенести отдельно в консольный проект. Он считает только имена событий процесса. Не запускайте соседние HTTP-вызовы в этом процессе. Сопоставьте RequestStart и RequestHeadersStart с serverComplete из независимого счётчика сервера.

Используется только локальная библиотека FaultServer, без Runner и внешних адресов. Кратность зависит от runtime. Данные синтетические. [Материалы исследования](../../experiments/HTTP-RETRY-003/source-references.md) · [Код](Program.cs).
