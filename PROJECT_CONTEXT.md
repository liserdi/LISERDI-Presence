# LISERDI Presence — контекст проєкту для наступного чату ChatGPT

**Дата цього знімка:** 2 січня 2027 року  
**Призначення файлу:** швидко ввести новий чат у контекст проєкту. Це огляд, а не заміна вихідного коду, README чи детального журналу змін.

## 1. З чого починати наступний чат

**Актуальний стан на 02.01.2027:** обидва репозиторії `LISERDI-Presence` і `LISERDI-Presence-Releases` відкриті (Public). Останній публічний реліз — **v0.4.269**, створений 02.01.2027; у ньому один компактний EXE `LISERDI-Presence-Net10.exe` розміром 1 039 998 байтів. Для запуску обов'язковий **.NET 10 Desktop Runtime x64**. Self-contained EXE (~75 МБ) не збирається і не додається до нових релізів.

Поточні публічні фіди в `LISERDI-Presence-Releases`:
- AION 2 Coupons: 3 підтверджені активні Global-коди (`AION2WITHYOU`, `SEASON2CELEBRATION`, `THANKSFROMAION2`).
- Twitch Drops: 2 Global кампанії з 7 нагородами кожна — Season 2 `Holidays in Atreia` і нова `Holiday Twitch Drops`; перегляд завершується 06.01.2027 08:59 CET, зароблені нагороди можна забрати до 20.01.2027 08:59 CET.

Останні перевірені автоматичні запуски: coupon monitor #78 (7 тестів, 0 помилок джерел, 3 активні коди), Twitch Drops monitor #83 (8 тестів, 4 джерела, 0 помилок; фід автоматично опублікований). Windows build #256 успішний: Core 2 + AION2 168 + App 53 = 223 тести, 0 помилок. Cron-розклади: купони кожні 30 хвилин, Twitch щогодини.

**CI:** публікація релізу залежить тільки від `PRESENCE_RELEASES_TOKEN`. Дублювальне збереження EXE в Actions Artifacts вимкнено. Workflow більше не читає `PRESENCE_FEEDBACK_WEBHOOK` і не вбудовує webhook у нові збірки; `FeedbackWebhookEndpoint.GetWebhookUrl()` повертає `null`, тому форма зворотного зв'язку лишається вимкненою до окремого рішення.

**Моніторинг даних (оновлено 02.01.2027):** coupon monitor запускається кожні 30 хвилин; Twitch Drops monitor — щогодини. Обидва workflow тепер не просто створюють GitHub Issues: вони читають офіційні Steam/NCSOFT оголошення, розбирають промокоди або кампанії, формують актуальний JSON і автоматично публікують його в `LISERDI-Presence-Releases/data/*.json` через `PRESENCE_RELEASES_TOKEN`. Сканери мають окремі тести; Twitch parser читає Steam announcement API, включно зі сплющеними таблицями нагород, нормалізує офіційні Steam URL і прибирає дублікати кампаній. Промокоди без офіційно підтвердженої межі терміну дії лишаються кандидатами, не потрапляючи до активного фіда. Community trackers — лише джерела виявлення, не підстава для публікації. Застосунок завантажує обидва фіди на старті й кожні 15 хвилин під час роботи; нові промокоди та Twitch Drops викликають відповідні Windows-сповіщення. Кожен фід має окремий `checkedAtUtc`, який сервер оновлює раз на годину, тому UI розрізняє останню перевірку джерел і останню зміну вмісту списку. Дані фідів оновлюються без релізу нового EXE.

**Discord integration:** shared Application ID is embedded in `DiscordApplication.cs`; players must not enter or provide their own ID.

Перед будь-якими змінами:

1. Прочитати цей файл повністю.
2. Прочитати README.md та останні записи в кінці PROJECT_LOG.md.
3. Перевірити актуальний HEAD гілки main, останні GitHub Actions runs і найновіший реліз у публічному репозиторії. Дані нижче є знімком стану на 13.12.2026 і з часом застаріють.
4. Переглянути реальний код і тести перед тим, як робити висновки. Не вважати, що старі записи в документації описують поточну реалізацію.

**Правила роботи з власником проєкту:**
- Спілкуватися українською. Не переходити на російську.
- Користувач не є програмістом; виконувати роботу в GitHub, а не обмежуватися інструкціями чи уривками коду.
- Зміни вносити безпосередньо в main. Не створювати feature-гілки без окремого прохання.
- Після кожної зміни перевіряти CI. Не стверджувати, що щось зібрано, перевірено або опубліковано, якщо це не підтверджено.
- Усі важливі зміни фіксувати в PROJECT_LOG.md. Це єдиний журнал змін; не створювати альтернативні changelog-файли.
- Не додавати паралельні боти, окремі портали розробки чи зайві підсистеми. Не ускладнювати продукт без практичної потреби.
- Не зберігати секрети у вихідному коді, Git-історії чи повідомленнях чату. Для погодженого прямого Discord feedback webhook використовувати лише GitHub Actions secret і генерувати маскований payload під час складання. Це не захищає webhook від вилучення з готового EXE; вважати його компрометаційним і відкликати в разі витоку.
- Не генерувати нові зображення без прямого запиту. За потреби використовувати наявні або доречні готові ресурси.

## 2. Репозиторії та поточний реліз

**Основний репозиторій із вихідним кодом:**  
https://github.com/liserdi/LISERDI-Presence

**Публічний репозиторій релізів і даних:**  
https://github.com/liserdi/LISERDI-Presence-Releases

Стан релізів на 02.01.2027:
- Останній перевірений публічний реліз — v0.4.269. У ньому лише компактний EXE (1 039 998 байтів) і SHA256SUMS.txt. Старі релізи збережені як архів і можуть іще містити 75-МБ EXE.
- Новий pipeline публікує лише `LISERDI-Presence-Net10.exe` і `SHA256SUMS.txt`.
- Розмір компактного EXE має бути меншим за 20 МБ; очікувано близько 1 МБ.
- Self-contained збірка приблизно 75 МБ вилучена з build script, release assets і механізму автооновлення.
- Для першого запуску та автооновлень обов'язковий .NET 10 Desktop Runtime x64: https://dotnet.microsoft.com/en-us/download/dotnet/10.0.
- Автооновлення вибирає лише `LISERDI-Presence-Net10.exe`; fallback на великий EXE відсутній.
- Actions Artifacts не використовуються для дублювання релізних EXE.

Публікація в репозиторій релізів використовує GitHub Actions secret `PRESENCE_RELEASES_TOKEN`. Він має мати Contents: read/write лише для LISERDI-Presence-Releases. Ніколи не просити користувача надсилати значення токена в чат і не виводити його у логи.

## 3. Призначення програми

LISERDI Presence — локальний Windows-застосунок для AION 2. Він автоматично визначає активного героя, зокрема має підтримувати перемикання між основним героєм та альтами, і показує налаштований український Discord Rich Presence.

Основна цільова платформа користувача — AION 2 Global / Steam EU. Застосунок не має вимагати ручного вибору класу чи героя.

Головна мета — зрозуміло показувати в Discord, що користувач зараз грає в AION 2, який клас активний та які додаткові підтверджені поля він дозволив показувати. Не вигадувати активність гравця за непрямими ознаками.

## 4. Технічна архітектура

Рішення розділене на три проєкти:

- **Liserdi.Presence.Core** — ігронезалежні моделі сесії та визначення процесу гри. Не повинен залежати від WPF, Discord, Npcap або протоколу AION 2.
- **Liserdi.Presence.Aion2** — адаптер AION 2: захоплення трафіку, відстеження TCP-потоків, декодування протоколу та читання публічних даних NCSOFT.
- **Liserdi.Presence.App** — WPF-застосунок Windows, локальні налаштування, життєвий цикл, системний трей, автозапуск, оновлювач і Discord IPC.

Основні технології:
- C# / .NET 10, Windows x64.
- WPF + Windows Forms NotificationIcon для системного трея.
- SharpPcap, PacketDotNet та LZ4 для пасивного аналізу мережевого потоку.
- Discord Rich Presence через локальний IPC.
- Тести для Core та AION 2 adapter.
- Nullable увімкнений, TreatWarningsAsErrors увімкнений.

Орієнтири у вихідному коді:
- src/Liserdi.Presence.Core/
- src/Liserdi.Presence.Aion2/Capture/
- src/Liserdi.Presence.Aion2/Protocol/
- src/Liserdi.Presence.Aion2/Services/
- src/Liserdi.Presence.App/MainWindow.xaml та MainWindow.xaml.cs
- src/Liserdi.Presence.App/DiscordIpcClient.cs
- src/Liserdi.Presence.App/DiscordPresenceService.cs
- src/Liserdi.Presence.App/AppUpdateService.cs
- src/Liserdi.Presence.App/SelfUpdateInstaller.cs
- src/Liserdi.Presence.App/WindowsStartupService.cs
- src/Liserdi.Presence.App/PresenceSettingsStore.cs

Налаштування користувача зберігаються локально в %LOCALAPPDATA%\LISERDI\Presence. Оновлення не повинні видаляти або скидати їх.

## 5. Як визначається активний герой

### Npcap

Npcap використовується окремо встановленим драйвером. Інтеграція в застосунку використовує SharpPcap та пасивне захоплення TCP-трафіку:
- Спочатку пошук потрібного потоку відбувається широким TCP-фільтром.
- Після визначення потоку фільтр звужується до відповідного кінцевого вузла.
- При тривалій тиші пошук може знову розширюватися для виявлення перепідключення.
- Дані пакетів обробляються в обмеженій пам'яті. Запис сирих pcap-файлів вимкнений.
- Дані гри та визначена особистість героя не завантажуються на сервери LISERDI.

Npcap не входить до EXE та встановлюється користувачем окремо. Для поточної інтеграції важливий режим сумісності WinPcap API під час інсталяції Npcap. Якщо Npcap відсутній або доступ до пристроїв захоплення обмежений, застосунок має показувати зрозумілу помилку.

### Декодування та публічний профіль

AION 2 adapter витягує з підтримуваних повідомлень ігрової сесії активне ім'я героя, клас і server ID. Також підтримуються map ID та кількість учасників групи за відповідними повідомленнями.

Після локального визначення активної особистості клієнт NCSOFT виконує точний пошук і запит info для імені героя та server ID. Це read-only звернення до публічних вебендпоїнтів NCSOFT, які не є офіційно документованим стабільним API. Використовувати лише потрібні типізовані поля; не повертати повний JSON до UI або Discord.

З профілю можуть бути доступні server name, faction, Combat Power, Item Level та character level. Item Level може мати fallback на Gear Score з рядка групи лише якщо рядок точно збігається з активним героєм за ім'ям, server ID та класом. Невідомі/відсутні значення не вигадувати, а пропускати.

## 6. Discord Rich Presence і поточний інтерфейс

Головне вікно має три вкладки з фіксованою областю вмісту:
- **Прев’ю** — компактна картка, що повторює активність Discord: AION 2, клас/дані героя, поточна дія та таймер сесії. Довідкові абзаци й дубльований список полів прибрано. Таймер не показує пояснювальний текст до визначення героя.
- **Налаштування** — лише видимість полів у Discord, автозапуск Windows та оновлення. Прибрано блок «Підключення Discord», бо Application ID уже вбудований і гравцю нічого налаштовувати не потрібно.
- **Діагностика** — стан процесу AION 2, підключення Discord Desktop, .NET 10 Desktop Runtime x64 і встановлення Npcap. Тут же розміщені офіційні посилання на Runtime/Npcap та режим розробника з розширеною діагностикою.

Стан AION 2 та Discord оновлюється у фоні; перевірки Runtime і Npcap запускаються під час старту та повторно при відкритті вкладки «Діагностика». Відсутність .NET 10 Runtime не блокує програму: оновлювач використовує самодостатній EXE замість компактного варіанта. Відсутність Npcap перешкоджає автоматичному визначенню ігрової сесії.

Розмір вкладок не має залежати від висоти конкретного вмісту: TabControl займає фіксовану область в головній сітці, а сторінки використовують однакові параметри прокручування, щоб заголовки вкладок не перескакували.

У налаштуваннях після збереження з’являється коротке підтвердження або помилка. Автозапуск Windows зберігає свою миттєву дію при зміні перемикача. Оновлення, як і раніше, не завантажується без підтвердження гравця.

Інтерфейс українською. Для героя використовувати формулювання «ім’я героя» / «рівень героя», не повертати напис «Персонаж:». Application ID спільний та вбудований у застосунок; не просити гравців вводити свій ID.

За поточним кодом доступні окремі налаштування для імені героя, сервера, локації, Combat Power, Gear Score, фракції, легіона, кількості учасників групи, рівня героя, регіону, іконки класу та таймера. Гра AION 2 і визначений клас є основою присутності. Відсутні дані пропускаються.

### Discord application icon and class overlay — 2026-12-13

- The Discord Application Name and Application Icon are configured once in General Information for the shared application.
- The Rich Presence payload intentionally omits `large_image`, allowing Discord to use the configured Application Icon as the main activity image.
- When class-icon display is enabled, the app sends the uploaded class Art Asset key in `assets.small_image` and class/player metadata in `assets.small_text`.
- Expected lowercase Art Asset keys: `class_gladiator`, `class_templar`, `class_ranger`, `class_assassin`, `class_spiritmaster`, `class_sorcerer`, `class_cleric`, `class_chanter`, and `class_brawler`.
- NCSOFT CDN URLs are retained only for the local Preview. Brawler's CDN filename is `class_icon_fighter.png`, while its Discord asset key and in-game name remain Brawler.
- If the keys shown in the Developer Portal differ, update `Aion2ClassCatalog` to match the portal's exact lowercase keys.

Додано пасивне розпізнавання двох конкретних дій активного героя: збирання ресурсів і власного крафту. Вони показуються в окремому рядку Discord лише після відповідних серверних повідомлень. Синтетичні тести не замінюють перевірку в живій Global EU сесії; до такої перевірки не називати ці функції підтвердженими на комп'ютері користувача. Не виводити назви предметів, рецептів або кількість ресурсів.

Для іконки застосунку використовується наявний файл Assets/LiserdiPresence.ico; не створювати арт без потреби.

## 7. Системний трей і автозапуск

Реалізовано в коді та пройшло CI:
- Згортання вікна ховає його в системний трей.
- Закриття через хрестик також приховує застосунок, а не завершує роботу.
- Лівий клік на іконку відновлює вікно.
- Контекстне меню трея містить відкриття та повний вихід.
- Повний вихід має зупинити захоплення, runtime і Discord Presence.
- Є налаштування запуску разом із Windows.
- Реєстрація здійснюється для поточного користувача через HKCU Run, без прав адміністратора.
- Автозапуск використовує параметр --background і має запускати застосунок одразу прихованим у треї.
- Стан автозапуску потрібно повторно перевірити на реальному перезавантаженні Windows. CI не може підтвердити поведінку після reboot.

## 8. Сесія і таймер — відомий ризик для перевірки

Користувач повідомив, що під час проходження данжу таймер Discord-сесії скидався приблизно тричі; можлива кореляція з Alt+Tab, але причина не доведена.

У коді вже реалізовано такі виправлення:
- Не надсилати однакову Discord activity примусово кожні 30 секунд; надсилати її лише при зміні даних або перепідключенні IPC.
- Час початку Discord activity прив'язаний до першого виявлення активного героя та зберігається при зміні метаданих/перепідключенні Discord.
- Коротка втрата процесу AION 2 не повинна одразу обнуляти сесію: додано 15-секундний grace period перед очищенням.
- При оновленні чи перепідключенні Discord потрібно зберігати початковий timestamp.

**Це ще не вважається підтвердженим виправленням у живій грі.** Потрібно попросити користувача перевірити тривалу сесію в данжі, кілька Alt+Tab, короткі затримки/підвисання і можливе перепідключення мережі. Якщо таймер знову скинеться, дослідити повний шлях: Game Process Detector → AION2 Runtime → Discord IPC/Presence. Не списувати проблему автоматично на Alt+Tab чи мережу.

Користувач також хоче, щоб Discord показував стабільний час сесії. Не прибирати таймер без окремого погодження.

## 9. Автооновлення

Канал оновлень реалізовано:
- На старті застосунок перевіряє публічний GitHub Releases API; у Settings також є ручна перевірка.
- Перевірка отримує лише метадані релізу. EXE не завантажується, доки користувач не підтвердить це у вікні «Так, завантажити» / «Пізніше».
- Якщо користувач відмовився, завантаження не починається; версію можна перевірити та підтвердити пізніше.
- Після згоди EXE завантажується і перевіряється за SHA-256 та очікуваним розміром.
- Після успішної перевірки застосунок запускає updater helper і закривається. Helper чекає завершення основного процесу, зберігає резервну копію EXE, замінює файл, запускає нову версію і має виконати rollback у разі невдалого запуску.
- Окремої другої кнопки «Перезапустити та оновити» більше немає: згода перед завантаженням є єдиним кроком користувача.
- Оновлення не повинне змінювати Npcap, налаштування користувача чи інші сторонні файли.

Потрібен повний ручний end-to-end тест на Windows: відмова без завантаження → згода → завантаження → SHA-256 → заміна → запуск → перевірка rollback-сценарію. CI саме по собі цього не доводить.

## 10. Розмір застосунку та план щодо .NET Runtime

Поточна збірка публікується як **self-contained** Windows x64 EXE. Це включає .NET runtime та залежності всередині одного великого файлу. У релізі v0.4.67 розмір EXE становить близько 72,2 MiB.

Користувач порівнює розмір із альтернативним AION 2 Rich Presence застосунком, який мав приблизно 20–25 MB, і хоче значно зменшити завантаження.

Остання обговорена ідея, яку ще НЕ реалізовано:
- Перевірити **framework-dependent deployment** замість self-contained.
- Для WPF/Windows Forms потрібен саме **.NET 10 Windows Desktop Runtime x64**, а не лише базовий .NET Runtime.
- Передбачити зрозумілу перевірку/повідомлення або інсталятор, який пояснює, що Desktop Runtime відсутній, і відкриває офіційне завантаження Microsoft.
- Порівняти розміри після тестового publish і перевірити запуск на чистій Windows без Runtime та на машині, де Runtime уже встановлений.
- Не обіцяти точний майбутній розмір до експериментальної збірки.

Важливий технічний нюанс: якщо WPF-застосунок залежить від Desktop Runtime і він не встановлений, сама WPF-програма може не запуститися, щоб показати власний troubleshooter. Тому перевірку треба реалізувати на рівні інсталятора або малого launcher/bootstrapper, або чітко показати prerequisite у README/інсталяторі. Не вважати, що простий екран усередині WPF автоматично вирішує проблему.

Офіційна сторінка .NET 10: https://dotnet.microsoft.com/en-us/download/dotnet/10.0

Якщо буде перехід на framework-dependent publish, обов'язково оновити:
- scripts/publish-win.ps1;
- .github/workflows/ci.yml та текст релізу;
- README.md та PROJECT_LOG.md;
- логіку/документацію встановлення й діагностики Runtime;
- тести та реальну перевірку встановлення/оновлення.
Npcap при цьому все одно встановлюється окремо.

## 11. Обмеження безпеки та приватності

- Лише пасивне читання мережевих пакетів. Не надсилати, не інжектити, не повторювати та не змінювати пакети.
- Не читати пам'ять процесу гри, не використовувати hooks/injection, не модифікувати файли клієнта, не автоматизувати gameplay і не обходити античіт.
- Не записувати сирі pcap-файли та не завантажувати ігровий трафік/ідентичність героя.
- NCSOFT API є reverse-engineered website API; він може змінитися або обмежити запити.
- NCSOFT не підтверджувала й не схвалювала цей інструмент. Пасивний Npcap не можна описувати як гарантовано дозволений або безпечний для акаунта.
- Не копіювати код із GPL-3.0 DPS Meter до цього репозиторію без окремого ліцензійного рішення.
- Discord використовує локальний IPC та спільний вбудований публічний Application ID. Не просити Discord token, OAuth token, Client Secret чи пароль.

## 12. Що лишається зробити — пріоритети

1. **Перевірити безперервність таймера та сесії** у довгій живій грі, зокрема під час Alt+Tab, коротких лагів і перепідключення.
2. **Перевірити трей та автозапуск на Windows вручну:** minimize, close-to-tray, restore, Exit, запуск після reboot прихованим у треї.
3. **Перевірити автооновлення end-to-end**, включно з SHA-256, заміною файлу та rollback.
4. **Дослідити framework-dependent .NET 10 Desktop Runtime x64 deployment**, оцінити реальне зменшення EXE та реалізувати коректну перевірку Runtime/інсталяцію.
5. Перевірити перемикання між різними героями/альтами на Global EU та чи старий API-відгук не може перезаписати нову активну сесію.
6. Перевірити в реальній грі новий map-name catalogue, content-code classification, party-size та придушення Gathering в інстансах. Невідомий map ID не показувати гравцю.
7. Поступово звірити README.md та старі документи у docs/ із поточним кодом і PROJECT_LOG.md. У документації вже є застарілі твердження: PRODUCT_SCOPE.md і TECHNICAL_DIRECTION.md описують ранню версію та містять рішення, що не відповідають поточній реалізації; README.md має застарілу примітку щодо character level. Не використовувати їх як єдине джерело правди.
8. Після кожного етапу перевіряти CI й тестувати саме змінений сценарій на реальній Windows, коли це потрібно.

## Актуальні домовленості та найближчі задачі — 12.12.2026

- Спільний Discord Application ID: `1580948835113369644`. Він уже вбудований у застосунок; не показувати поле для введення й не просити гравців створювати власні Discord applications.
- Оновлення: спочатку лише перевірка метаданих релізу. Перед завантаженням обов'язково запитати підтвердження кнопками «Так, завантажити» / «Пізніше». Після згоди завантажити EXE, перевірити розмір і SHA-256, закрити програму, замінити EXE, запустити нову версію та повернути попередній файл у разі невдалого запуску.
- Текст у вікні підтвердження оновлення: лише розділ «Що нового», максимум три пункти по 140 символів. Версія відображається в заголовку; назва продукту, платформа та загальні вимоги не дублюються в описі.
- Користувач окремо наголосив, що сценарій оновлення потрібно перевірити особливо ретельно. Не вважати його повністю підтвердженим лише на підставі CI: потрібна ручна перевірка на Windows, включно з відмовою, згодою, завантаженням, заміною, повторним запуском і rollback.
- Користувач попросив підготувати повний перелік можливостей Discord Rich Presence та зберігати його в Excel для подальшого планування унікальних функцій. Excel-книга з шістьма аркушами була підготовлена, але її додавання до репозиторію ще не підтверджене. Не стверджувати, що вона вже є в `docs/`; наступний крок — акуратно додати саме бінарний файл до `docs/`, без зайвих змін інших документів.
- Не розширювати продукт лише копіюванням можливостей альтернатив. Використовувати їх як орієнтир, а власні функції визначати за доступними даними AION 2, достовірністю сигналів і користю для гравця.

## 13. Джерела істини в репозиторії

- **PROJECT_CONTEXT.md (цей файл):** стислий вступ і поточні ключові рішення; оновлювати при великих змінах.
- **PROJECT_LOG.md:** єдиний хронологічний журнал рішень, змін, CI та ручної перевірки.
- **README.md:** інструкція користувача; має відповідати фактичному релізу.
- **docs/PRODUCT_SCOPE.md, docs/TECHNICAL_DIRECTION.md, docs/DATA_SOURCE_RESEARCH.md:** історичні/product research документи; перевіряти на актуальність, бо частина змісту вже застаріла.
- **Вихідний код, тести, останні CI runs і фактичний публічний реліз:** остаточне підтвердження того, що реально реалізовано й опубліковано.

**Головне правило:** не покладатися лише на цей snapshot. Спочатку перевірити поточний main та GitHub Actions, потім продовжувати з останнього підтвердженого стану.


## Діагностика непрацюючого білда — 2026-12-12

- Перевірка збірки №68: компіляція, тести, self-contained publish та публікація публічного релізу завершились успішно. Це не доводить роботу Npcap у реальній ігровій сесії.
- Порівняння з попередньою базовою версією показало, що AION 2 identity parser не змінювався; у нових збірках додалися періодичне читання статистики Npcap із timer callback та активний Discord IPC PING.
- У наступному виправленні видалено опитування Npcap statistics і активний PING. Відповідь на PING, ініційований самим Discord, залишається. IPC frame тепер записується одним буфером.
- Додано поетапні capture counters (heartbeats, game flows, decoded frames, invalid frames/bundles, identities) і TCP reassembly integration test.
- Поточний стан після цього запису треба перевірити за новим CI та live Global EU тестом; доки користувач не підтвердив запуск, вважати проблему остаточно вирішеною не можна.


## Regression hardening — CI result — 2026-12-12

- Fix commit: `8f0ecfa72bf252234305b82f57c10a32f077b642`.
- CI run #69: success (Restore, Build, Test, self-contained publish, artifact upload and public release publication).
- Published binary release: `v0.4.69` — https://github.com/liserdi/LISERDI-Presence-Releases/releases/tag/v0.4.69.
- New TCP-flow integration test passes with out-of-order segment delivery, 3 heartbeat markers, frame decoding and active-character identity parsing.
- Removed Npcap native device-statistics polling from the capture-health timer and client-initiated Discord IPC PING. Discord-initiated PING handling (PONG reply) remains.
- Technical diagnostics now show the capture stages. The user's live Global EU test is still outstanding; do not describe character detection as fixed until it is confirmed on the user's PC.


## Auto-update file-lock fix — 2026-12-12

- Exact cause found in AppUpdateService.DownloadUpdateAsync: the output FileStream used FileShare.None and was still open when File.Move attempted to rename the partial download. On Windows that can throw the reported "The process cannot access the file because it is being used by another process" IOException.
- Fixed by closing the output stream in an inner await-using scope before moving the file.
- Partial and completed staged EXE names now include a GUID; FileMode.CreateNew and non-overwriting File.Move prevent collisions across concurrent instances or already running updater helper files.
- SHA-256 and expected-size validation remain unchanged. New CI and a real Windows update test are required before considering the issue fully resolved.


## Оновлення назв локацій та Discord-картки — 12.12.2026

- Map-load `21 36` тепер зберігає і map ID, і content code (u8 на body offset 43). Розрізняємо open world, expedition, sealed dungeon, інші instances та stronghold; Altgard (map 1110 через Rift) не класифікуємо як dungeon.
- Додано власний перевірений каталог map ID → назва. Невідомі локації не показують сирий ID.
- Статус Gathering не публікується в Discord у dungeon/instance контексті; зміна карти скидає попередній transient activity. Crafting залишається окремим статусом.
- Discord не відображає перенос рядка всередині Rich Presence state. Тому стан компактний в один рядок: клас, нікнейм і коротке значення бойової сили мають пріоритет; повні додаткові дані показуються в підказці при наведенні на іконку класу. Preview використовує той самий формат.
- Додані тести парсингу map content code, каталогу, невідомих ID та класифікації Altgard/instance.
- CI та живий тест Global EU ще очікуються. У реальній грі перевірити expedition, збір Odyle/reward, повернення у відкритий світ і звичайне resource gathering.


## Українські назви локацій — 12.12.2026

- У каталозі кожен map ID зберігає оригінальну англійську назву та окрему українську для відображення.
- Rich Presence і локальний preview використовують українські назви підземель та відомих відкритих зон.
- `GetName` залишився для англійського оригіналу; `GetNameUk` повертає український переклад. Це спрощує подальшу звірку назв і можливе перемикання мови.
- Додані тести на оригінали, переклади, формат підпису підземель і відкриті зони.
- Переклади є власною локалізацією LISERDI Presence, не офіційними рядками NCSOFT.


## Discord Rich Presence — структура картки — 12.12.2026

- `details` показує нікнейм → клас → рівень → бойову силу, після них додаткові ввімкнені поля.
- `state` показує поточну дію → локалізовану локацію → розмір групи, якщо його ввімкнено.
- Коли активної дії немає, рядок може містити лише локацію. Невідома локація не приховує саму дію.
- Попередній перегляд повторює структуру Discord: AION 2 → дані персонажа → дія та локація → таймер сесії.
- Додано окремий Windows App test project. Він перевіряє порядок полів, дію разом із локацією, невідому карту, відображення локації без активності та ліміт Discord у 128 символів.
- Парсер, визначення активностей, таймер та логіка визначення типу карти не змінювалися.
- CI №88 має перевірити поточну реалізацію. Після збірки потрібна також візуальна перевірка в Discord Desktop.


## Latest handoff — 2026-12-12

- Current work is on `main`; latest feature changes are committed directly there.
- Discord stat display now uses `CP` (Combat Power) and `GS` (Gear Score), compacted to whole thousands (e.g. 134590 -> 134К). Settings labels match these names.
- AION 2 map ID/content code are now retained during active-character/twin switches, while character-specific API/party/gear/activity data is reset. A full game-client shutdown still clears the session.
- Hidden capture diagnostics now report counts for map, activity and party updates, plus the last decoded map ID/content code. Ask for a screenshot of the expanded `Технічна діагностика` only if the map is still missing after installing the next release.
- Regression tests cover compact CP/GS output, map retention on character change and map-event diagnostics. Await Windows CI for compile/test/publish confirmation before sharing a new EXE.


## Latest display-format adjustment — 2026-12-12

- Gear Score (GS) now displays one decimal place in thousands (e.g. 2.1К, 2.5К, 3.2К, 1.6К). Standard rounding is to the nearest tenth, with midpoint values rounded away from zero.
- Combat Power (CP) stays in whole thousands (e.g. 134590 -> 134К).
- Added regression tests for the Gear Score decimal formatting. Await Windows CI and public release before asking the user to install.


## Dungeon map handoff fix — 2026-12-12

- The missing-location issue was traced to capture filtering, not the Fire Temple map catalogue: the catalogue already contains 600021–600023.
- AION 2 changes TCP connections when entering/leaving instances. The old game stream announces a redirect with opcode `16 36`; the map-load record `21 36` arrives from the new server.
- The decoder now signals the redirect, stops consuming the retiring stream, and Npcap restores the broad TCP filter immediately. FIN/RST on the active flow is a fallback. A newly validated game stream is then selected as before.
- Tests cover redirect handoff, Fire Temple map ID 600021, late old-flow packets and FIN recovery. Await Windows CI and a live in-game confirmation.


## CP/GS placement adjustment — 2026-12-12

- Discord's lower text row (`state`) now shows current activity → localized location → CP → GS → party size.
- The upper text row (`details`) keeps nickname → class → level and the other enabled character metadata, but no longer includes CP or GS.
- CP remains in whole thousands; GS retains one decimal place. The tooltip still contains the full optional information.
- Added/updated tests for state ordering and Gear Score formatting in its new row. Await CI and release.

## Direct CP/GS values and location in the character row — 2026-12-12

- The upper Discord text row now shows nickname → class → concise Ukrainian map name instead of character level. The level remains available in the image hover tooltip.
- The lower row shows current action → CP → GS → group size; location appears only in the upper row.
- CP and Item Level are now parsed from the local character's own AION 2 records: `56 36` and `1D 56`. These values override the public-profile fallback and do not depend on the character's class.
- Pre-identity CP/Item Level packets are replayed after a new identity is detected only when they arrived within a two-second window, preventing stale values from the previous character from being reused.
- Hidden capture diagnostics now include CP/GS update counts and the last decoded values. This will distinguish a missing game packet from a formatting or settings issue.
- Added tests for the wire records, Cleric pre-identity handoff, diagnostics and updated Discord line structure. Await Windows CI and live confirmation on the user's Cleric.

## Corroded Decontamination Facility map — 2026-12-12

- Added Sanctuary map ID `620011` to the map-name catalogue as `Corroded Decontamination Facility` / `Іржавий комплекс знезараження`.
- Added a regression test for content code 80 and the Ukrainian dungeon label. No network decoder changes were needed.
- Await Windows CI and user's live in-game verification.


## Global AION 2 map-name catalogue — 2026-12-12

- Canonical implementation: `src/Liserdi.Presence.Aion2/Models/Aion2MapCatalog.cs`; regression tests: `tests/Liserdi.Presence.Aion2.Tests/Aion2MapCatalogTests.cs`.
- The dictionary preserves both the exact English map title and the Ukrainian display label for every known Map ID. Multiple IDs may intentionally point to the same map or to different difficulty tiers.
- The expanded catalogue includes Abyss (20, 22, 23), Eltnen (1011), Poeta (100001–100002), story/dungeon families (101xxx, 110xxx, 111xxx, 142xxx, 151xxx–154xxx), sealed dungeons (310xxx and 320xxx), existing expeditions (600xxx), Sanctuary locations (620xxx), and high-level dungeons/trials (800xxx–910xxx).
- Trial records preserve difficulty in the location name: Depository of Fates (910041–910046) and Chamber of the Dead (910061–910067). Chalice of Muspel has separate map IDs for the 4500 and 4300 equipment-level variants (620021 and 620022).
- IDs and English titles were checked against individual AION 2 Global pages in https://aion2.gaming.tools/maps. It is a community-maintained reference, not an official NCSOFT source. Unknown IDs continue to produce no label; do not guess missing IDs from sequence patterns.
- Live in-game validation remains pending. If a location still fails to appear, compare its observed map ID against this catalogue first, then investigate capture/decoder behavior.

### Map-catalogue test correction — 2026-12-12

- CI #112 caught omitted map dictionary rows for Eltnen and several high-level instance IDs; the build succeeded but tests failed, so no release was published.
- The missing rows were added, and fallback instance classification now uses exact verified IDs for mixed map families so strongholds are not accidentally treated as dungeons.
- The next Windows CI run must pass before distributing the new map catalogue.



### Live party count — 2026-12-12

- The old `Група 5` value came from Group Finder opcode `02 97`, whose five means room capacity/slots. It was not a live member count.
- Correct source: `00 92` live PartyInfo record. It contains the actual member count (including the player) and party capacity (currently 5). Rich Presence uses the compact format `Група x/5`.
- `02 97` remains only for the exact active-character Gear Score fallback; it must never publish party count.
- `1F 92` party disband and observed `1F 93` player-leave reasons clear the current party snapshot.
- Force/raid decoding is deliberately not implemented: its current public protocol description is unconfirmed. Live Global EU verification remains pending.


### Product UX update — 2026-12-12

- Ordinary mode remains focused on Discord Presence preview, connection indicators, configurable Discord fields, Windows startup and updates.
- Detailed Npcap/API/session diagnostics are available only through the opt-in Developer Mode setting (off by default).
- The developer panel contains capture status/counters, active-session summary, NCSOFT profile status, startup diagnostics and a manual copy-report action. The report intentionally omits character name, server id and packet contents; there is no telemetry/upload.
- A one-time first-run guide explains Npcap, Discord Desktop and AION 2 startup. Background/tray startup defers the guide until the user opens the window.
- The update approval prompt displays a short summary of the release body before download consent.
- Do not add DPS/FPS/HPS meters, combat overlays, maps, buff timers or other meter-like modules. Product scope remains Discord Rich Presence only.

### Group protocol implementation follow-up — 2026-12-12

- 00 92 is parsed as a real PartyInfo record: count includes the local player, capacity is five. Parser skips each complete variable-length member record and packed booleans, then reads the trailing reason.
- 02 97 remains Group Finder room data and may be used only as the exact active-character Gear Score fallback; its room size never sets PartySize.
- 1F 92 disband and 1F 93 player-left clear party state. Force/raid is unconfirmed and stays unsupported.
- Synthetic tests now construct real-shaped variable-length PartyInfo members and use varint frame lengths.
- CI #114 failed three tests due to the old one-byte test frame helper; #115 corrected the frame helper; #116 is the current complete-party-parser validation. Do not distribute a release until the latest CI is green.


### Release highlights automation — 2026-12-12

- GitHub Actions reads the final "Release highlights" section from PROJECT_LOG.md and uses its Ukrainian bullet list as the public release body.
- Update this block whenever a new user-visible feature/fix should appear in the next update prompt. Keep it concise and user-facing.
- The in-app updater uses the release body, so actual highlights appear before download consent.


## 9. Updates and optional .NET runtime

- Releases retain `LISERDI-Presence.exe` as a self-contained Windows x64 fallback for machines without .NET.
- A second asset, `LISERDI-Presence-Net10.exe`, is framework-dependent and requires the x64 .NET 10 Windows Desktop Runtime.
- The updater prefers the smaller asset only after detecting the required Desktop Runtime; otherwise it downloads the self-contained asset. When upgrading from older releases that contain only the self-contained file, the updater falls back to that file.
- The first-run wizard links to the official Microsoft .NET 10 download page, but installing .NET is optional.

## 10. Protocol observation privacy

- Developer Mode can manually collect only decoded opcode, full frame length, occurrence count and first/last UTC timestamps.
- Export is local CSV under LocalAppData. No raw payloads, IP addresses or character names are written; no automatic upload exists. The collector is off by default and capped at 4096 distinct opcode/length pairs.
- Map ID support already exists and is unchanged. No boss-stage, combat meter or DPS-meter feature is included.


## Navigation layout correction — 2026-12-13

- The tab sidebar uses `TabStripPlacement="Left"` to match the custom WPF template. The header `TabPanel` is no longer hosted in a nested `ScrollViewer`, preventing focus-driven auto-scroll or menu movement.
- Preview, Settings and Diagnostics use consistent centered content widths. The Preview activity card remains left-aligned internally so it continues to resemble Discord.
- Only XAML layout/styles and project notes changed; capture, protocol decoding, Discord IPC and update logic remain untouched.

## UI layout correction — 2026-12-13

- MainWindow.xaml is restored to the pre-centering layout (the v0.4.123 layout) with only `TabStripPlacement="Left"` retained to match the WPF sidebar template.
- App.xaml removes only the ScrollViewer around the three tab headers; its padding is preserved as a TabPanel margin. Other styles and page content remain unchanged.
- No forced centering or max-width changes remain. Confirm the resulting menu behavior visually on Windows.


## Preview layout update — 2026-12-13

- The Preview tab now uses a full-area soft gradient canvas with a wide Discord-style activity card, larger class emblem and clearer text hierarchy.
- Existing preview element names and the data formatting path are preserved; no game logic or outgoing Discord Presence fields changed.
- Verify the visual balance at the user's normal Windows display scaling before considering the layout final.


### Class emblem accent in the app Preview — 2026-12-13

- The Preview tab adds a restrained class-specific halo and tinted frame around the existing official class emblem.
- The underlying official NCSOFT CDN image is unchanged. This is a local WPF visual effect only; Discord Rich Presence still references the original monochrome CDN image.
- No altered game-art files are included or redistributed. For colored emblems inside Discord itself, obtain authorized/custom images and upload them as assets for the shared Discord application, then switch the Rich Presence payload to those asset keys.


### Release-notes parser correction — 2026-12-13

- The CI release-note step now selects the last `## Release highlights` section in `PROJECT_LOG.md`, not the first historical occurrence. This keeps each new public release aligned with the newest appended change notes.
- The first release after the Preview accent change (v0.4.127) was built and published successfully, but its generated notes used the previous highlights. The corrected parser is included in the next CI-triggered build.


## Passive refresh behavior — 2026-12-13

- The runtime now refreshes the active character's public NCSOFT profile every five minutes without waiting for a map transition or repeated identity packet.
- This scheduled refresh affects only API-derived profile data. Game-owned live values still update when AION 2 sends their corresponding server records; the passive Npcap reader does not send requests to the game or fabricate a full map snapshot.
- The loop is cancellation-aware and stops with the runtime service. Existing in-memory map/session state is retained during profile refresh.


## Main tab layout and instant settings — 2026-12-14

- The former Preview and Settings tabs are consolidated into a scrollable Головна tab.
- Four component status tiles are displayed first: AION 2 client, Discord Desktop, .NET 10 Desktop Runtime x64 and Npcap.
- The Discord activity preview appears below the status tiles in its own visually distinct panel.
- Discord visibility checkboxes are on the same page and save/apply immediately. Rapid changes are serialized before writing settings.json, preventing overlapping temporary-file writes.
- Windows startup and update actions remain available on the main page. Detailed diagnostics and Developer Mode remain on their own tab.
- No capture, protocol parsing, API or Discord IPC behavior was changed.


## Data synchronization LED — 2026-12-14

- Added a small round LED next to the Discord preview heading.
- Green: a recognized AION 2 protocol record arrived within 25 seconds.
- Yellow: no recognized record for 25–60 seconds.
- Red: Npcap stopped/error/not installed, AION 2 process not detected, or no recognized records for over 60 seconds.
- Tooltip explains the current state. UI updates on protocol records and the regular UI refresh cycle.


## Coupon tab — 2026-12-15

- Added a dedicated «Промокоди» tab for confirmed active AION 2 Global coupons. Each card shows the code, rewards, expiry label, verification date and official source link, with one-click copy.
- The app reads the JSON feed at `https://raw.githubusercontent.com/liserdi/LISERDI-Presence-Releases/main/data/aion2-coupons.json`. Updating coupon data in the public releases repository does not require a new application build.
- The feed is refreshed on startup, when the tab is revisited after six hours, and on manual request. The app stores a validated cache under `%LOCALAPPDATA%\LISERDI\Presence` and uses it when the network is unavailable.
- Only entries explicitly marked confirmed and active, with an HTTPS source on an approved official host, are displayed. Entries with an exact expired timestamp are hidden.
- The feed contains the currently confirmed Global codes `SEASON2CELEBRATION` and `THANKSFROMAION2`. The first ends with the 10 March 2027 maintenance; the second ends 3 March 2027 at 08:00 CET.
- Coupon feed parsing, source validation, active-state filtering and expiry filtering have unit tests. No player identity or game session information is sent to the feed host.


## AION 2 coupon monitoring and notifications — 2026-12-15

- Added tray balloon notifications for newly added confirmed active Global coupon codes. The first successful feed load establishes a baseline and does not notify about already-existing codes.
- Seen coupon codes are persisted in %LOCALAPPDATA%\\LISERDI\\Presence\\known-coupon-codes.json so restarts do not repeat notifications.
- Clicking the existing tray balloon uses the existing BalloonTipClicked handler to restore the app. The coupon tab can then be selected by the user.
- Official monitoring sources: PURPLE Lounge AION2 feed and AION 2 Steam news. Automated monitoring is implemented separately from the desktop client; candidates must be checked against the original official announcement before being added to the active JSON feed.

- A scheduled GitHub Actions workflow checks official PURPLE Lounge and AION 2 Steam News sources every 30 minutes. It creates a review issue for a newly detected code candidate; it deliberately does not publish candidate text into the active feed without human verification of Global region, rewards and expiry.
- The desktop app checks the remote coupon feed hourly while running, including while minimized to the system tray.


## Завершений етап UI та промокодів — 2026-12-15

- Оновити візуальну систему WPF: світлу нейтральну палітру, стриманий фіолетовий акцент, радіуси, розміри кнопок і навігацію. Не додавати важких анімацій чи тіней.
- Вкладка «Промокоди» має локально зберігати відмітки використаних кодів у `%LOCALAPPDATA%\\LISERDI\\Presence\\used-coupon-codes.json`. Після встановлення позначки картка компактно показує перекреслений сірий код, а опис/нагороди/джерело й копіювання приховуються. Повторне натискання галочки знімає позначку.
- Залишити наявний механізм Windows-сповіщень про нові Global-коди; не дублювати known-code tracking.
- Npcap має використовувати те саме оформлення офіційного посилання, що й .NET 10. Посилання вже розташовані поруч на головній сторінці.
- Discord Rich Presence може містити до двох кнопок. Додати кнопку на сторінку останнього релізу; другу кнопку «Наш Discord» додати після отримання постійного invite URL від власника.
- Windows CI #150 і всі тести пройшли; опубліковано v0.4.150. Автоматичний WPF smoke test перевіряє створення та розкладку картки промокоду. Фактичний вигляд вікна на ПК власника все одно потребує ручної перевірки; кнопку Discord також перевіряти через інший акаунт.

## Ручна синхронізація та історія версій — 2026-12-15

- На головній сторінці є кнопка «Спробувати синхронізацію». Вона перезапускає Npcap capture і TCP/decoder tracker, а потім примусово оновлює публічний профіль персонажа, якщо identity вже відома.
- Це не active request до AION 2: програма залишається пасивним спостерігачем. Кнопка не може змусити сервер відправити відсутній map-load/self-info пакет; локація, група й ігрова активність оновляться лише коли гра надішле відповідні записи.
- Кнопка «Історія змін» поряд із перевіркою оновлень завантажує останні п'ять унікальних стабільних релізів. Дублікати однакових release notes, чернетки та prerelease пропускаються.
- Історія показує версію, дату та короткі release highlights у окремому WPF-вікні.
- Нові методи покриті unit-тестами. Після внесення змін перевірити Windows CI та публічний реліз.

## Межі пасивної синхронізації — 2026-12-15

- Кнопка ручної синхронізації перезапускає прослуховування та форсує оновлення публічного профілю NCSOFT, якщо identity вже визначено.
- Вона не викликає запитів/дій у клієнті AION 2. Map, group та activity поля можуть оновитися лише після відповідних повідомлень гри.
- Надійний сценарій первинного визначення — запустити LISERDI Presence до входу в AION 2 або використати повторну синхронізацію, коли потік гри ще надсилає необхідні записи.
- Історія змін показує до п’яти останніх стабільних релізів із різними описами; дублікати однакового release notes не займають окремі місця.


## Головна сторінка: пріоритет прев’ю та налаштувань — 2026-12-15

- На початку вкладки «Головна» розташовані попередній перегляд Discord та налаштування активності.
- Зону прев’ю оформлено світлим лавандовим тлом із заокругленою рамкою; сама картка збережена в темному стилі, близькому до Discord.
- Блок стану підключення переміщено нижче налаштувань активності, поруч з автозапуском Windows та перевіркою оновлень.
- Збережено наявні елементи та обробники: ручна синхронізація, індикатори AION 2/Discord/.NET/Npcap, автозапуск та кнопки оновлення/історії.
- Для смуг прокручування додано вузький заокруглений повзунок із фіолетовим підсвічуванням при наведенні; протокольна та серверна логіка не змінювалася.
- Windows CI має підтвердити XAML build і тести; фактичне відображення на ПК власника все одно потребує ручної перевірки.


## Резервні джерела промокодів і вкладка Twitch Drops — 2026-12-15

- Основні джерела промокодів залишаються офіційними: PURPLE Lounge AION2 та Steam News.
- До монітора додано два резервні незалежні трекери: Aion2Classes та Kinah Ledger. Вони скануються лише для пошуку можливих кодів у секціях активних Global-кодів; сторонні записи не потрапляють автоматично в активний JSON.
- Додано окремий публічний фід data/aion2-twitch-drops.json у LISERDI-Presence-Releases.
- У застосунку є окрема вкладка «Twitch Drops». Вона показує активні кампанії, кампанії з відкритим вікном отримання вже зароблених нагород і майбутні кампанії; завершені приховуються автоматично за датами.
- Типи кампаній відокремлено: внутрішньоігрові нагороди за перегляд та Twitch-бейджі, для яких потрібна платна підписка/подарована підписка. Платний бейдж не позначається як предмет AION 2.
- Фід перевіряється при запуску, при відкритті вкладки та щогодини; є локальний кеш для роботи без мережі.
- Окремий погодинний монітор перевіряє офіційну сторінку NCSOFT, Steam News, DropScope і TwitchDrops.app. Він оновлює одну службову review-issue у приватному репозиторії; неперевірена кампанія не публікується автоматично.
- Початковий фід показує Aion 2 Badge як платний Twitch-бейдж до 19.12 та Daevasgiving як кампанію із завершеним переглядом, але відкритим дедлайном отримання зароблених нагород до 24.12.2026.


## Анонімний зворотний зв’язок — 2026-12-16

- У шапці головного вікна є кнопка «Зворотний зв’язок». Форма має три категорії: помилка, пропозиція, інше; відповідь автору не передбачена.
- Повідомлення надсилається напряму в окремий Discord-канал через webhook. До Discord embed додаються лише категорія, текст і версія програми; не надсилаються ім’я героя, сервер, пристрій, мережеві пакети, локальні журнали або контактні дані.
- Максимальна довжина повідомлення — 1500 символів. Discord mentions вимкнені через `allowed_mentions.parse=[]`. Адреса перед відправленням перевіряється на HTTPS, домен discord.com і шлях webhook API.
- Початковий URL не зберігається у Git. GitHub Actions secret `PRESENCE_FEEDBACK_WEBHOOK` використовується скриптом складання для генерації трьох XOR-маскованих фрагментів. Готовий EXE можна дослідити з реверс-інжинірингом; це обфускація, не криптографічний захист.
- Публікація EXE та релізу пропускається, доки secret не налаштований. Після додавання secret потрібно повторно запустити Windows build workflow через workflow_dispatch.
- Потрібна ручна перевірка відправлення в реальний Discord-канал після публікації; CI перевіряє формування payload, валідацію адреси й завантаження WPF-форми, але не може підтвердити фактичне надходження в канал.
