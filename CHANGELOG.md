# Журнал змін

Нові записи додаються зверху.

## [0.1.0-dev] — 2026-12-08

### Додано
- Налаштовано швидший release-профіль: `opt-level=3`, без LTO, 16 codegen units.
- Перший Windows source prototype на Rust/eframe з українським вікном та однією кнопкою.
- Підключення WASAPI audio engine, DSP, config і Windows endpoint crates з Vidar v0.4.1, commit `615e5b97667a754d8409c70191c0d460f3a4457f`.
- RNNoise через pure-Rust `nnnoiseless 0.5.2`.
- Маршрут фізичний мікрофон → обробка → render endpoint уже встановленого VB-CABLE.
- Автоматичний вибір фізичного default mic із fallback на доступний фізичний мікрофон.
- Windows CI workflow для форматування, компіляції, тестів і release build.
- Ліцензійні повідомлення та нотатки реалізації.

### Обмеження
- Windows CI: форматування, `cargo check` і unit-тести пройшли; додано статичний guard для runtime-мережі, release-збірка та публікація тимчасового артефакту ще перевіряються. Реальний мікрофон і Discord не перевірені.
- Cargo.lock, EXE, інсталятор і runtime network audit ще відсутні.
- VB-CABLE встановлюється окремо; Windows default devices не перемикаються.

## [0.0.0] — 2026-12-08

- Створено приватний репозиторій і початкову документацію.
- Проведено початковий аудит Vidar та Getsu.
