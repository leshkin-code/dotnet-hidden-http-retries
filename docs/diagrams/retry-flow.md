# Обработка EOF в HTTP/1.1

Показана ветвь [проверенной версии](../../experiments/HTTP-RETRY-003/source-references.md) без отмены, `Expect: 100-continue`, прокси, аутентификации и перенаправлений. Схема охватывает исследованные корректные префиксы ответа и EOF при чтении.

```mermaid
flowchart TD
    A["HttpClient.SendAsync"] --> P["Пул: retryCount = 0"]
    P --> S["Выбрать соединение, _canRetry = false, отправить запрос"]
    S --> R{"Первое чтение вернуло 0 байтов?"}
    R -->|Да| C{"request.Content is null?"}
    C -->|Да| Y["_canRetry = true"]
    C -->|Нет| E["HttpIOException: ResponseEnded"]
    Y --> E
    R -->|Нет| H{"Статус и заголовки полны?"}
    H -->|EOF при дочитывании| E
    H -->|Да| V["Пул возвращает ответ"]
    V --> B{"Тело прочитано полностью?"}
    B -->|Да| OK["Вернуть ответ"]
    B -->|Нет| F["Ошибка буферизации вне пула"]
    E --> M["Dispose и MapSendException"]
    M --> T{"AllowRetry равен RetryOnConnectionFailure?"}
    T -->|Нет| X["Передать исключение вызывающему коду"]
    T -->|Да| L{"retryCount равен 3?"}
    L -->|Да| X
    L -->|Нет| I["Увеличить retryCount на 1"]
    I --> S
```
