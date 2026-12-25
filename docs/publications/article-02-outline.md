# 2. Как устроены транспортные повторы в HttpClient

**Тезис.** Соединение классифицирует ошибку, а пул решает, остались ли дополнительные попытки.

1. От [цепочки вызовов](../../experiments/HTTP-RETRY-003/runtime-source-analysis.md) перейти к HttpConnection.SendAsync и _canRetry. Показать, что внешняя проверка повторного использования сообщения расположена выше цикла.
2. Сравнить B01 и B02, начальный EOF и первый байт H. Проследить MapSendException → AllowRetry → RetryOnConnectionFailure → HttpConnectionPool. Раскрыть арифметику MaxConnectionFailureRetries, начальная отправка плюс максимум три.
3. Разобрать [пример 04](../../examples/04-expect-continue/README.md), E02/E09/E17. Что происходит с отложенным телом, как возможность отмены отправки влияет на допуск повтора?
4. Сопоставить P09 и P06, затем N03 и XN03. Для ConnectionReset показать ошибку потока вместо успешного чтения нуля. Не присваивать TCP-флаги по коду исключения.
5. [Сравнить версии](../../experiments/HTTP-RETRY-004C/runtime-source-comparison.md). Уточнить границы [доступных настроек](../retry-control.md).

**Материал.** [EV04, EV06–14, EV17](../evidence-index.md), [карта строк](../../experiments/HTTP-RETRY-003/source-references.md), [схема B](diagrams-index.md), [таблица](evidence-tables.md) V07 и V09–V14. Подписывать стадии чтения и полные сообщения отдельно.
