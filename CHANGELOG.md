# Журнал змін

Нові записи додаються зверху.

## [0.2.0-dev] — 2026-12-09

### Додано
- DPDFNet Voice HD як основну модель шумозаглушення через ONNX Runtime 1.32.0 CPU.
- Спектральний VAD для DPDFNet, щоб уникнути додаткового RNNoise side-chain.
- RNNoise збережено як резервну модель, якщо DPDFNet або ONNX Runtime не завантажуються.
- Інтерфейс показує фактично активну модель, причину fallback та навантаження аудіообробки.
- Підготовку DPDFNet/ONNX Runtime і RNNoise build weights із перевіркою SHA-256.
- Portable-пакет містить EXE, модель ONNX, onnxruntime.dll і супровідні ліцензії.
- Окремий Windows CI smoke-test, який завантажує справжню DPDFNet-модель через ONNX Runtime та перевіряє обробку аудіокадрів.

### Перевірено
- Windows CI для commit 1dedec718cb35f2dcabbd6baa59be61b71895518: форматування, compile, unit-тести, Release build і пакування завершилися успішно.
- Portable ZIP створено; у ньому є EXE, DPDFNet Voice HD ONNX, ONNX Runtime DLL, ліцензії, Cargo.lock та інструкції.

### Ще не перевірено
- Результат нового runtime smoke-test після його додавання до CI.
- Фактичний звук у Discord, якість голосу, затримка та CPU на HP ZBook.
- Runtime-відсутність мережевих з'єднань у готовому бінарному файлі.

## [0.1.0-dev] — 2026-12-08

### Додано
- Перший Windows source prototype на Rust/eframe з українським вікном та однією кнопкою.
- Підключення WASAPI audio engine, DSP, config і Windows endpoint crates з Vidar v0.4.1, commit 615e5b97667a754d8409c70191c0d460f3a4457f.
- RNNoise через pure-Rust nnnoiseless 0.5.2.
- Маршрут фізичний мікрофон → обробка → render endpoint уже встановленого VB-CABLE.
- Автоматичний вибір фізичного default mic із fallback на доступний фізичний мікрофон.
- Windows CI: форматування, статичний runtime-network guard, компіляція, тести, release build та завантаження артефакту.
- Release-профіль: opt-level=3, без LTO, 16 codegen units.
- Ліцензійні повідомлення та нотатки реалізації.

### Перевірено
- Windows CI для commit 2367d4ad7fe07c756e1e9076d526a9d4a86a8be8 завершив усі кроки успішно.
- Створено тимчасовий ZIP-артефакт з liserdi-voice.exe та Cargo.lock.
- SHA-256 ZIP: 9b66e8dc6c4038494a5972fdc3ed1d5f42a162e9555b5552ec1460d295a36425.

### Обмеження
- Це тестова збірка, а не реліз. Реальний мікрофон, Discord, затримка, стабільність і runtime-мережа ще не перевірені.
- Cargo.lock є в CI-артефакті, але ще не закомічений у репозиторій.
- VB-CABLE встановлюється окремо; Windows default devices не перемикаються.
- Інсталятор і аудит ліцензій транзитивних залежностей ще не готові.

## [0.0.0] — 2026-12-08

- Створено приватний репозиторій і початкову документацію.
