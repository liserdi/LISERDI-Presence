# Зафіксовані upstream-ревізії

Дата фіксації: **2026-12-08**.

Ми читаємо upstream-код для аудиту, але ще не імпортували його в цей репозиторій. Для подальшого відтворення аудиту використовувати саме ці commit SHA, а не поточний стан гілок upstream.

| Проєкт | Гілка | Commit SHA | Commit |
|---|---|---|---|
| Vidar | main | 615e5b97667a754d8409c70191c0d460f3a4457f | chore(release): v0.4.1 |
| Getsu | main | 96e08b27b9ddeeee28fe0023fb9ca3f6bb466ade | chore: remove unused v1.1 tray preview image |

## Постійні посилання

- Vidar commit: https://github.com/skraga/vidar/commit/615e5b97667a754d8409c70191c0d460f3a4457f
- Getsu commit: https://github.com/skttr87/getsu/commit/96e08b27b9ddeeee28fe0023fb9ca3f6bb466ade

## Правило імпорту

Перед копіюванням файлів:
1. Перевірити ліцензію саме за цим commit.
2. Перевірити файл і його історію.
3. Додати збережений copyright/license notice.
4. Перевірити third-party imports та runtime network access.
5. Зафіксувати, які рядки/файли змінено після запозичення.
6. Не переносити бінарні драйвери або моделі без окремої перевірки походження, ліцензії та SHA-256.

Якщо пізніше оберемо інший upstream commit, додати новий запис із датою та причиною; не перезаписувати історичну базову ревізію.
