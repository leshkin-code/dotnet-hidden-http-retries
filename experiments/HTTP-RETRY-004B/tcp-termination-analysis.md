# Закрытие сокета и ошибка приложения

## Пакетное подтверждение — BLOCKED

До запусков проверены команды tshark, dumpcap, wireshark, tcpdump, стандартные каталоги Wireshark и Npcap, драйвер npcap.sys, службы npcap и npf. Доступный стек захвата loopback не найден. В текущем контексте без прав администратора `pktmon status` сообщил об отказе доступа к драйверу, `netsh trace show status` не распознан. Захват не запускался. Ничего не устанавливалось, настройки сети и права не менялись.

ShutdownSend означает успешный вызов Shutdown(Send). ResetRequested означает настройку и обратное чтение нулевого linger. Ни одна запись не доказывает наличие конкретного TCP-флага. EOF здесь — ноль при чтении в непустой буфер. ConnectionReset и ConnectionAborted — значения SocketErrorCode в наблюдаемых исключениях. Нельзя заменять ими пакетную трассу.

## Неожиданный результат и дополнительный контроль

**EXPERIMENTALLY CONFIRMED.** В основной серии после полностью прочитанного GET в N02 и N03 наблюдались одинаковые нулевые чтения и четыре доставки. Сервер N03 запросил нулевой linger, затем освободил TcpClient. В N10/N11 до разбора сообщения клиентская запись завершилась, чтение закончилось ConnectionAborted. Сервер не вызывал чтение, поэтому фактическое поступление данных в ядро неизвестно.

**SOURCE CONFIRMED.** [TcpClient.GetStream и Dispose](https://github.com/dotnet/runtime/blob/e90aefe1c96f1632dd6892fb72fc179ef60d64a6/src/libraries/System.Net.Sockets/src/System/Net/Sockets/TCPClient.cs#L254-L299) создают поток с владением сокетом и освобождают этот поток. Без потока TcpClient сам вызывает InternalShutdown. [NetworkStream.Dispose](https://github.com/dotnet/runtime/blob/e90aefe1c96f1632dd6892fb72fc179ef60d64a6/src/libraries/System.Net.Sockets/src/System/Net/Sockets/NetworkStream.cs#L388-L415) для своего сокета вызывает InternalShutdown(Both) перед Close. Только установки linger недостаточно для изоляции поведения аварийного закрытия.

После основной серии записан [отдельный план](supplement-protocol.md). Во всех девяти вариантах X сервер дополнительно вызывает [Socket.Close(0)](https://github.com/dotnet/runtime/blob/e90aefe1c96f1632dd6892fb72fc179ef60d64a6/src/libraries/System.Net.Sockets/src/System/Net/Sockets/Socket.cs#L987-L998) непосредственно до освобождения владельца. При нулевом таймауте [Socket.Dispose](https://github.com/dotnet/runtime/blob/e90aefe1c96f1632dd6892fb72fc179ef60d64a6/src/libraries/System.Net.Sockets/src/System/Net/Sockets/Socket.cs#L3427-L3452) выбирает аварийное закрытие. [InternalShutdown](https://github.com/dotnet/runtime/blob/e90aefe1c96f1632dd6892fb72fc179ef60d64a6/src/libraries/System.Net.Sockets/src/System/Net/Sockets/Socket.cs#L3545-L3558) пропускает уже освобождённый сокет. Это проверка двух последовательностей API. Причина отличия на уровне пакетов остаётся неизвестной.

| X | Аналог | TCP всего | Зачётных полных | Наблюдение зачётного вызова |
|---|---|---:|---:|---|
| [XN03](supplemental/XN03.json) | N03 | 1 | 1 | ConnectionReset при чтении после GET |
| [XN05](supplemental/XN05.json) | N05 | 1 | 1 | То же с пустым объектом |
| [XN07](supplemental/XN07.json) | N07 | 1 | 1 | ConnectionReset при чтении после POST |
| [XN09](supplemental/XN09.json) | N09 | 1 | 1 | То же после четырёх байтов тела |
| [XN11](supplemental/XN11.json) | N11 | 1 | 0 | ConnectionReset уже при записи, чтения нет |
| [XP03](supplemental/XP03.json) | P03 | 2 | 1 | Ошибка чтения старого потока до заголовков, затем ошибка чтения нового после доставки |
| [XP05](supplemental/XP05.json) | P05 | 1 | 1 | ConnectionReset на упреждающем чтении после начала отправки |
| [XP07](supplemental/XP07.json) | P07 | 1 | 1 | То же после полного GET |
| [XD03](supplemental/XD03.json) | D03 | 2 | 1 | ConnectionReset при проверке прежнего потока, новый дал 200 |

Каждая строка 5/5. Везде одна зачётная попытка записи заголовков. В 40 зачётных вызовах цепочка HttpRequestException(Unknown) → IOException → SocketException(ConnectionReset). В XD03 ошибка потока не вышла из SendAsync. Итого 45 процессов, 20 прогревов, 65 вызовов, 55 TCP, 60 полных сообщений, из них 40 зачётных. Отдельно от основной выборки.

## Что нужно для независимого подтверждения

1. Отдельно согласовать с владельцем доступ к инструменту с поддержкой IPv4 loopback и ограниченного захвата. При необходимости владелец обеспечивает установку и права.
2. Перед захватом добавить в диагностическую версию стенда паузу после bind и до первого вызова, вывести локальный порт и регистрировать пары портов каждого accept. Текущая версия этого шага не выполняет.
3. Выбрать только loopback и фильтр захвата `tcp and host 127.0.0.1 and port <порт_стенда>`. Запустить один синтетический сценарий, остановить захват сразу после его завершения. Исключить посторонние соединения по обеим парам адресов и портов, направлению и времени.
4. Локально сопоставить последовательность SYN, FIN, RST, ACK с журналами. Сохранить только обезличенные метки, направления, флаги, длины и порядковый номер потока. Не помещать полные трассы и полезную нагрузку в Git.
