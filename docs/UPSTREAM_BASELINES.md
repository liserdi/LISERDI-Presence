# Зафіксовані upstream-ревізії

Дата фіксації: **2026-12-08**.

| Проєкт | Призначення | Commit SHA |
|---|---|---|
| Vidar v0.4.1 | WASAPI engine, DSP, config, Windows audio endpoints | `615e5b97667a754d8409c70191c0d460f3a4457f` |
| Getsu 1.4.0 | Лише референс простого UX | `96e08b27b9ddeeee28fe0023fb9ca3f6bb466ade` |

Постійні посилання:
- https://github.com/skraga/vidar/commit/615e5b97667a754d8409c70191c0d460f3a4457f
- https://github.com/skttr87/getsu/commit/96e08b27b9ddeeee28fe0023fb9ca3f6bb466ade

## Поточне використання

- `vidar-audio`, `vidar-config`, `vidar-dsp`, `vidar-win` підключаються з pinned Git revision у кореневому Cargo.toml.
- Код Vidar не копіюється у власне дерево LISERDI Voice; зміна upstream SHA потребує окремого перегляду.
- Vidar desktop UI, updater, автоінсталятор і branding для VB-CABLE не використовуються.
- RNNoise підключений через `nnnoiseless 0.5.2`, BSD-3-Clause. Власний адаптер — `src/denoiser.rs`.
- VB-CABLE не включено й не встановлюється програмою. Користувач отримує його лише з офіційного сайту: https://vb-audio.com/Cable/

## Правило імпорту й оновлення

Перед зміною залежностей перевірити відповідний commit, ліцензію, історію, runtime network access і повний ланцюг залежностей. Зберігати notices та контрольні суми моделей/runtime-компонентів. Не переносити бінарні драйвери або моделі без окремої перевірки.
