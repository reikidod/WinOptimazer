# WinOptimizer Design System v4 — Website Blue

> **Приоритет:** интерфейс приложения и сайт используют единую визуальную систему. Любое UI-изменение следует этим токенам.

Основа: Windows 11 Fluent, фирменная голубая/синяя палитра сайта WinOptimizer, тёмный desktop-вариант для длительной работы.

## Принципы
1. Слои вместо декоративных эффектов: окно → боковая панель → рабочая поверхность → hover.
2. Один акцент: голубой `#00B4F4`; насыщенный синий `#0078D4` используется для активных состояний и градиентных переходов.
3. Контраст иерархии: основной текст `#F4F8FF`, вторичный `#B8C8DC`, подписи `#8FA4BD`.
4. Компактные прямоугольные контролы, тонкие границы, минимум теней.
5. Не ломать существующее: все ключи ресурсов, команды, bindings, настройки и навигация сохраняются.

## Токены (Themes/DarkTheme.xaml)
| Назначение | Значение |
|---|---|
| Окно | #0D1625 |
| Боковая панель | #111D2E |
| Карточка | #17263A |
| Карточка hover | #20334B |
| Поле ввода | #101B2B |
| Граница / hover | #2B4058 / #3B5875 |
| Акцент | #00B4F4 |
| Акцент насыщенный | #0078D4 |
| Текст | #F4F8FF / #B8C8DC / #8FA4BD |
| Бренд-градиент | #00B4F4 → #0078D4 |

Новые цвета добавлять через существующие токены, не хардкодом в XAML.

## Геометрия и компоненты
- Карточки: радиус 4–8, рамка 1 px, без постоянных теней.
- Кнопки и поля: радиус 5–8, чёткие hover/focus состояния.
- Навигация: компактные прямоугольные пункты; выбранный пункт выделяется синим rail и мягкой акцентной заливкой.
- Основные действия: синий/голубой акцент, белый или тёмный контрастный текст по фактической контрастности.
- Анимации короткие и функциональные; без масштабирования и декоративного свечения.

## Запреты
- Не менять скроллбары без прямой просьбы.
- Не подменять иконку приложения.
- Без размытия/«стекла», неоновых свечений и декоративных градиентов.
- Сохранять русскую локализацию, все команды, bindings, настройки и навигацию.

## Перед коммитом UI-изменений
Проверить: XAML валиден, ключи ресурсов сохранены, фокус виден, контраст достаточен, нет скачков layout, CI на beta зелёный.


## Control Center visual direction (Signal)

- Default surface: deep charcoal with logo-green operational accent (#00C58E).
- Avoid neon gradients, glow, glass, decorative blobs and promotional hero banners.
- The dashboard hero is a status-and-actions panel.
- Metric cards prioritize label, live value, context, threshold and recent history.
- Information groups use technical rows and separators instead of floating cards.
- Interactive states use a clear accent border or rail, not shadows or scale effects.
- Preserve the existing WinOptimizer icon and all command bindings when changing layout.


## Dashboard redesign — telemetry console

The home screen uses one unified four-channel telemetry panel rather than four isolated floating cards. CPU, memory, graphics and storage share a common measurement grid with thin dividers, compact history traces and consistent hierarchy. Additional drives are shown as full-width inventory rows so the drive name, usage bar, capacity summary and utilization percentage can be compared at a glance. Preserve live bindings and command behavior when changing this layout.


## Control Desk refresh — November 2026

The visible application surface uses a native desktop control-desk language: strong page headings, compact rectangular navigation and action controls, bordered work panels, and a restrained active-state rail. Avoid decorative gradients, floating cards, oversized rounded tiles, and English-only telemetry labels in Russian UI. Preserve all existing bindings, commands, theme selection, and the shared WinOptimizer brand icon.
