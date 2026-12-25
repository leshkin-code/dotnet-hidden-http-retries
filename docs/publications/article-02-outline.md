# 2. Под капотом HttpClient: как .NET принимает решение о повторной отправке

**Тезис.** Соединение классифицирует ошибку, а пул решает, остались ли дополнительные попытки.

1. От [цепочки вызовов](../../experiments/HTTP-RETRY-003/runtime-source-analysis.md) перейти к HttpConnection.SendAsync и _canRetry. Показать, что внешняя проверка повторного использования сообщения расположена выше цикла.
2. Сравнить B01 и B02, начальный EOF и первый байт H. Проследить MapSendException → AllowRetry → RetryOnConnectionFailure → HttpConnectionPool. Раскрыть арифметику MaxConnectionFailureRetries, начальная отправка плюс максимум три.
3. Разобрать [пример 04](../../examples/04-expect-continue/README.md), E02/E09/E17. Что происходит с отложенным телом, как возможность отмены отправки влияет на допуск повтора?
4. Сопоставить P09 и P06, затем N03 и XN03. Для ConnectionReset показать ошибку потока вместо успешного чтения нуля. Не присваивать TCP-флаги по коду исключения.
5. [Сравнить версии](../../experiments/HTTP-RETRY-004C/runtime-source-comparison.md). Сопоставить [результаты 11.0.0](../../experiments/HTTP-RETRY-006/README.md) с привязкой сборки к исходникам. Уточнить границы [доступных настроек](../retry-control.md).

**Материал.** [EV04, EV06–14, EV17](../evidence-index.md), [карта строк](../../experiments/HTTP-RETRY-003/source-references.md), [схема B](diagrams-index.md), [таблица](evidence-tables.md) V07 и V09–V14. Подписывать стадии чтения и полные сообщения отдельно.

Сопоставить [V02](../../experiments/HTTP-RETRY-006/raw/linux/net11/V02.json) и [V07](../../experiments/HTTP-RETRY-006/raw/linux/net11/V07.json) с [веткой EOF](https://github.com/dotnet/runtime/blob/deae2e32bf0e018e09d64597b7c59b62b73bb3ce/src/libraries/System.Net.Http/src/System/Net/Http/SocketsHttpHandler/HttpConnection.cs#L652-L664). По [хронологии](../../experiments/HTTP-RETRY-UPSTREAM-001/upstream-research.md) отделить цель восстановления соединений в PR #48758 от риска повтора операции в #86714. Обсуждение не гарантирует срок исправления.
