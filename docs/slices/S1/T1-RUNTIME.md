# T1: фактический игровой маршрут

28.10.2026, s1.0.1-dev, отдельные build/release iterations. Полный T1 не passed.

Native launcher .app: синтетический аккаунт создан, вход выполнен, подписанный mac universal2 release установлен. Проверки подписи/repair независимо подтверждены отдельным reviewer.

IPC: первая и вторая попытки выявили перенаправление Unity stdout в Player.log. Raw OS streams + обязательный `-logFile -` в launcher исправили канал: реальный клиент r3/r4 несколько минут живёт с heartbeat и получает каталог через launcher. Не логировать сообщения IPC/nonce.

Материалы: исходный native render почти белый, причина — OBJ basename-prefix в MTL names. Content semantic mapping исправлен, actual r3/r4 кадр показывает грунт/металл/дерево и читаемый HUD. F12 сохраняет фактический кадр в persistentDataPath; первый кадр — evidence/menu-r3.png (только preview, не весь маршрут).

Linux: Mono x64 под эмуляцией падает до gameplay; interpreter не помог. IL2CPP ARM64 потребовал узкий documented vendor patch sysroot.base и правильный architecture API. Native ARM64 r4 собран, ELF machine183 проверен; runtime image linux/arm64. Dedicated поднят с S1_SERVER_READY, нет Mono и отсутствующего AppUI plugin (неиспользуемые AI editor/runtime packages исключены из project dependencies, их source cache не удалялся).

Игровой вход: клиент r4 выбирает мир Enter, получает билет через launcher и подключается к native Linux dedicated. В реальном HUD — 100 HP/24 патрона/0 ₽, стартовый агрегат подтверждён в отдельной world DB. Обнаружено отсутствие local Avatar.Streaming binding, из-за чего собственный native input отсылал нулевое движение. Исправление в клиенте r5, целевой retest далее в этом же T1.

Открыто: движение/задание/бой/тайник/артефакт/возвращение, второй реальный клиент, reconnect/restart без потери/дубликатов, негативный network regression, измерения и native Windows runtime. Последний пока не доступен.

## Пройденный локальный игровой маршрут r5

Реальный macOS universal2 клиент, запущенный native launcher из проверенной установки r5, вошёл в нативный Linux ARM64 IL2CPP dedicated. Native keyboard/mouse прошли маршрут: старт24ammo → quest у торговца → 3 подтверждённых выстрела/смерть мутанта (21ammo) → тайник+12 (33ammo) → detector/search/подбор артефакта в насосной → sprint return → сдача+1500 ₽. World DB прочитана отдельно: quest2, stash=true, artifact=false, money1500, ammo33, HP100; позиция около(-.64,.03,5.4). Повторный E у торговца не увеличил баланс. Свойство local Avatar.Streaming в r5 исправлено, native движение действительно работает.

Кадры: evidence/artifact-r5.png и evidence/expedition-complete-r5.png, сняты самим исполняющимся клиентом F12. HUD на завершённом quest ещё требует высоты панели; вывеска насосной зеркальна, content yaw исправлен в исходнике, ещё нужна генерация/сборка. Эти кадры показывают фактический прогресс, не объявляют законченный визуальный эталон.

Полный T1 ещё открыт: два одновременных клиента, reconnect/restart и негативные network cases, измерения/звук, актуальный Windows native runtime.


## Пакет s1.0.3-dev — 28.10.2026

macOS universal2, Windows64 и native Linux ARM64 IL2CPP собраны, profile .3/NGO103. Подписан локальный r8/sequence6; native launcher обновлён после штатного завершения предыдущего owner route. Новый явный route подтвердил `S1_SERVER_READY s1.0.3-dev` и открыл launcher. Сравнение read-only summary с restart-before: полное равенство,1500 ₽/18ammo/quest2/stash/UID hash. Это проверка bootstrap, не migration admission: персонаж ещё не входил.

Format2/inventory:35 independent neutral checks пройдены; см. T1-REVIEW и INVENTORY-03. Серверные действия/руки/заряд и HUD собраны, но native пользовательский маршрут, таймеры/interruptions и focus retest отсутствуют: Mac заблокирован, ручная разблокировка запрошена. Старые r5 кадры не подтверждают .3. Полный T1 не пройден, приёмки владельца нет.


## Native r8 после разблокировки

Подписанная установка через native launcher и вход .3 состоялись. UI:1500 ₽,18/30 loaded,18total,quest2,10,7/45кг; I показал фактические предметы/фиксированные связи. Независимый read-only SELECT с парсером Format2: identity hash совпадает restart-before, все persistent поля неизменны, position тоже. Persistent state Format2; без повторной выдачи патронов.

Q включает серверный детектор: заряд уменьшился с3600 до3583,2959с, попытка Fire отклонена сообщением о двух руках без расхода патрона. Q выключает, R после3с сообщает «Запасной магазин пуст», total18 сохраняется. После штатного закрытия окна, нового запуска через launcher и входа UI снова1500/18/quest2/3584с (округление вверх); read-only state неизменен. Переключение на launcher не потратило патроны в этом наблюдаемом эпизоде; это не исчерпывающий input fuzz. Кнопку выхода в игровом меню не удалось надёжно подтвердить; AX close штатно завершил клиент.

Отдельный новый синтетический аккаунт через UI регистрации/входа получил60ammo,loaded30,0₽,quest0,10,6/45кг. Далее внешний ввод изменил положение/боезапас во время задержки CUA; эти действия не считать автоматическим QA evidence. Запрошено уточнение о владении окном. Пароли не сохранены в отчётах; после reset CUA прежние RAM credentials недоступны.

Найдена визуальная ошибка: К-1 остаётся видимым с детектором, хотя сервер Fire запрещает. В source добавлены show/hide и крепление модели детектора к камере; контент подготовил собственную ручную модель. Исправление ещё собирается, не включено в evidence r8. Кадры: evidence/inventory-migrated-r8.png, reconnect-r8.png.


## Завершение native .3 маршрута и r9

После явного ответа владельца продолжить автоматический прогон текущий синтетический персонаж с8ammo сохранён. Проверены R→movement cancel; неподвижная R3с успешна без измененияtotal; E у тайника5с→+12loose,total20; T0,8с→loose11/spare5 приtotal20; R3с→loaded5. Задание выдало футляр, детектор с зарядом позволил получить общий artifact. Reviewer READONLY подтвердил exactresourceUID и единственного владельца. Сдача→1500/quest2/артефакт изъят; повторE не дал денег. Reviewer:1durable sale, gen1consumed, gen2Unclaimed/newUID, связанное событие. Боевой эпизод владельца не выдаётся за независимый прогон новой баллистики.

r9/sequence7: macOS/Win/LinuxARM64 собраны, actual native launcher установилr9. После clientupdate вход восстановил20total/5loaded/11loose/1500/quest2/прежнийзаряд. Q показал ручнойдетектор и скрылК-1; Q обратно вернулК-1. Кадр detector-r9.png. Затем клиент штатно закрыт, ownerroute штатно остановлен и снова запущен. Native .3 READY; все3 сохранённых summary+items_hash до/после restart полностью равны, включая текущие20ammo/1500/3405,4143с. Same-character UI admission после именно serverrestart не проверен; RAM credentials утрачены при предыдущем CUA timeout, авторизация не обходилась.

Рабочий launcher ждёт вход; маршрут tools/s1/Запустить-S1.command. Остаются fullT1 ограничения по плану: nativeWindows, pair .3, собственный бой новойбаллистикой, анимация/использование имущества, материалы, transport, точныйtick/audio. S1 не принят владельцем.


## Приёмка владельцем

28.10.2026, МСК: владелец прямо подтвердил «принимаю срез». Принят показанный S1, профиль `s1.0.3-dev`, release `s1.0.3-dev-macos-r9` (sequence7). Приёмка владельцем не означает полного passed T1; ранее перечисленные непроверенные пункты сохранены.
