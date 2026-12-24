# HTTP-RETRY-004B · Замена соединения и повторная доставка

**В P09 сервер принял два TCP-соединения, но зачётный GET только один раз. В P06 первый зачётный GET пришёл по прогретому соединению, ещё три — по новым.** Количество соединений само по себе не даёт кратность доставки.

[План](protocol.md) · [Окружение](environment.json) · [Свежие соединения](fresh-connections-analysis.md) · [Пул и фазы отказа](pooled-connections-analysis.md) · [Закрытие сокета](tcp-termination-analysis.md) · [Исходники](source-references.md) · [Разбор](runtime-source-analysis.md)

## Состав наблюдений

24 декабря 2026 года, Windows 10.0.26300 x64, SDK 10.0.405, .NET 10.0.16, Release, HTTP/1.1 exact. Пять новых процессов на строку. В обеих сериях по пять совпадений по кратности и исходу в каждой строке. Наблюдения не исключались.

| Серия | Процессов | Прогревы | Зачётные вызовы | TCP всего | Зачётные попытки заголовков | Зачётные блоки сервера | Зачётные полные |
|---|---:|---:|---:|---:|---:|---:|---:|
| N | 55 | 0 | 55 | 115 | 115 | 105 | 105 |
| P | 60 | 60 | 60 | 180 | 165 | 165 | 160 |
| D | 15 | 15 | 15 | 30 | 15 | 15 | 15 |
| [Основная](raw/) | 130 | 75 | 130 | 325 | 295 | 285 | 280 |
| [Дополнительная X](supplemental/) | 45 | 20 | 45 | 55 | 45 | 40 | 40 |

В основной серии с прогревом 205 SendAsync и RequestStart, 370 пар RequestHeadersStart/Stop, 30 пар RequestContentStart/Stop, 325 пар ConnectionEstablished/Closed, 360 начатых сообщений и блоков, 355 полных, 40 прочитанных байтов тел. Зачётные исходы — 30 ответов 200, 90 ResponseEnded и 10 Unknown с ConnectionAborted. Прогревы вернули 200. X проведена по [дополнительному плану](supplement-protocol.md) после наблюдения EOF при нулевом linger. Суммарно 175 процессов, 270 вызовов, 380 соединений и 415 полных сообщений, включая 95 прогревов.

## Воспроизведение из корня

```powershell
dotnet build -c Release
dotnet run -c Release --no-build --project src/HttpRetry.Runner -- connections --iterations 5
dotnet run -c Release --no-build --project src/HttpRetry.Runner -- abortive --iterations 5
./scripts/check-connections.ps1
./scripts/check-connections.ps1 -Directory experiments/HTTP-RETRY-004B/supplemental -Abortive
```

Команды запуска печатают новый каталог в results. Передайте его скрипту через `-Directory` и укажите `-Iterations` при изменении числа запусков. Для отдельной строки можно добавить `--case P09` к connections или `--case XN03` к abortive, затем `-Case P09` или `-Case XN03` при проверке. Консоль стенда суммирует оба вызова. Скрипт отдельно выводит зачётные попытки, блоки и полные запросы. Количество повторов не задано проверкой.

**SOURCE CONFIRMED.** Удаление непригодного кандидата и обработка RetryOnConnectionFailure находятся в разных циклах. **EXPERIMENTALLY CONFIRMED.** Опровергнуты предположения об обязательной повторной доставке при каждом новом соединении, необходимости прогрева и эквивалентности всех способов закрытия. **BLOCKED.** Независимое подтверждение FIN/RST. **NOT MEASURED.** Приватные поля, состояние буферов ядра, другие версии и ОС.

[Заметки для статьи](article-notes.md) · [Вопросы для 004C](open-questions.md) · [Схема](../../docs/diagrams/retry-flow.md).
