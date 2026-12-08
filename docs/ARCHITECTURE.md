# Архітектура LISERDI Voice

**Статус:** перший Windows source prototype додано. Збірка та апаратні перевірки ще не пройдені.

## Основний сценарій

Головний екран містить назву, одну велику кнопку старт/стоп і короткий статус. Налаштування пристрою та діагностика не повинні захаращувати основний екран.

## Потік аудіо прототипу

Фізичний мікрофон  
→ WASAPI capture  
→ Vidar DSP (high-pass, denoise interface, gate, leveler, limiter)  
→ RNNoise через pure-Rust `nnnoiseless`  
→ WASAPI render у playback endpoint VB-CABLE  
→ recording endpoint VB-CABLE у Discord.

Обробка потокова, 10-мс блоками при 48 кГц; запис аудіо на диск не передбачено.

## Компоненти

| Компонент | Реалізація |
|---|---|
| Desktop UI | Rust + eframe, мінімальне українське вікно |
| WASAPI engine | `vidar-audio`, pinned Git commit |
| DSP | `vidar-dsp`, pinned Git commit |
| Windows endpoints | `vidar-win`, pinned Git commit |
| Settings baseline | `vidar-config`, pinned Git commit |
| Noise suppression | `nnnoiseless 0.5.2`, RNNoise на CPU |

Повний commit SHA та правила походження коду описані в [UPSTREAM_BASELINES.md](UPSTREAM_BASELINES.md).

## Вибір пристроїв

- Використовується поточний Windows default capture microphone, лише якщо він фізичний та активний.
- Якщо default microphone віртуальний або недоступний, вибирається фізичний fallback.
- Вхідні віртуальні пристрої відкидаються, щоб не створювати feedback loop.
- Для виходу шукається лише playback endpoint VB-CABLE.
- Програма не змінює Windows default input/output.
- У Discord користувач вручну вибирає recording endpoint кабелю (зазвичай `CABLE Output`).

## Чому RNNoise спочатку

У Vidar є DPDFNet/ONNX, але його runtime-модель і ONNX Runtime додають складність першій збірці. Для першого прототипу обрано pure-Rust `nnnoiseless`: це дозволяє перевірити весь live audio path без окремого 78-МБ RNNoise weight bundle або нативного C build step.

DPDFNet залишається кандидатом наступного етапу. Рішення прийматиметься після реальних CPU/latency та A/B тестів на HP ZBook.

## Приватність і мережа

- У застосунку немає updater, telemetry, cloud inference або запису аудіо.
- Build-time Cargo завантажує залежності з GitHub/crates.io.
- Runtime-відсутність мережевих з'єднань ще треба підтвердити зовнішнім тестом.

## Критерії готовності MVP

1. Windows build та unit tests проходять.
2. Аудіопотік працює щонайменше 30 хвилин без underrun/overrun.
3. Discord чує чистий звук через VB-CABLE.
4. Кнопка старт/стоп не залишає мікрофон у некоректному стані.
5. Runtime не відкриває мережевих з'єднань.
6. Голос не записується на диск.
7. A/B-тест підтверджує природність голосу й відсутність обрізання початків слів.
8. CPU та end-to-end latency виміряні на цільовому ноутбуці.
