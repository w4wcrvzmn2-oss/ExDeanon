# ExDeanon — анализ цен

Десктоп-приложение для аптечного ценообразования: сводит ваш прайс с прайсами поставщиков и конкурентов (формат **DBF**), рассчитывает рекомендованную цену и записывает её обратно в DBF. Умеет работать в фоне (трей) и по расписанию.

> Локальный инструмент под Windows на .NET 8 / Avalonia. Сетевые данные (FTP, локальные/сетевые DBF) обрабатываются на машине пользователя; ничего наружу не отправляется.

---

## Возможности

- **Сведение прайсов.** Загрузка локальных DBF и/или скачивание прайсов по **FTP/FTPS**. Сопоставление товаров по штрихкоду **EAN13** и по нормализованному наименованию.
- **Ценообразование.** Итоговая цена = цена самого дешёвого конкурента/поставщика **− 1** (после индивидуальной %-корректировки каждого источника). Если внешней цены нет — остаётся ваша.
- **Режим «Общая наценка».** Подбор единого процента наценки от закупа по всему портфелю.
- **Запись в DBF.** Кнопка «Одобрить» пишет рекомендованные цены прямо в исходный DBF (через временный файл и атомарную замену; файл-источник читается снапшотом, не блокируется).
- **Автоматизация.** Несколько независимых задач: набор прайсов, отметка «наш», %-корректировка и интервал по таймеру. Задачи выполняются в фоне из системного трея.
- **Экспорт в Excel** (`.xlsx`) через ClosedXML.
- **Экспорт/импорт источников** прайсов в JSON — чтобы не настраивать заново.
- **Удобство настройки:** автоопределение колонок из файла DBF, дублирование источника, скрытие неуместных полей по режиму.
- **Надёжность:** регистрация кодовых страниц (DOS-866 / Windows-1251 / UTF-8), глобальные обработчики исключений, запись стартовых ошибок в лог.

## Технологии

- **.NET 8**, **Avalonia UI 11** (Fluent), архитектура **MVVM** (CommunityToolkit.Mvvm)
- **NDbfReader** — чтение DBF, ручная побайтовая запись DBF для обновления цен
- **FluentFTP** — загрузка прайсов по FTP/FTPS
- **ClosedXML** — экспорт отчёта в Excel
- Хранение настроек — JSON в `%LocalAppData%\ExDeanon`

## Структура

```
ExDeanon/
├─ Models/        — модели данных и настроек
├─ ViewModels/    — MVVM-логика окон
├─ Views/         — Avalonia-разметка (.axaml)
├─ Services/      — парсинг DBF, ценообразование, экспорт, FTP, автоматизация, настройки
├─ Converters/    — конвертеры биндингов
├─ Assets/        — иконки
└─ Program.cs     — точка входа
installer/        — Inno Setup-скрипт и скрипт публикации
```

## Сборка

Требуется **.NET 8 SDK**.

```bash
# отладочная сборка
dotnet build ExDeanon/ExDeanon.csproj -c Debug

# релиз: один exe (нужен .NET 8 Desktop Runtime на целевой машине)
dotnet publish ExDeanon/ExDeanon.csproj -c Release -r win-x64 \
  --self-contained false -p:PublishSingleFile=true -o publish
```

Полностью автономный билд (без установленного .NET на машине) — добавьте `--self-contained true`.

После публикации копируйте **всю папку** `publish` целиком: рядом с `ExDeanon.exe` лежат нативные библиотеки (Skia, HarfBuzz, ANGLE), без них приложение не запустится.

## Использование (коротко)

1. **Справка → FTP** — добавьте источники прайсов (локальный файл или FTP), укажите колонки (или нажмите «Колонки из файла»). Отметьте свой прайс как «Наш прайс (Топ)».
2. **Process** — сводит прайсы и считает рекомендованные цены, показывает таблицу.
3. **Одобрить** — записывает рекомендованные цены в ваш DBF.
4. **Справка → Автоматизация** — задачи по таймеру для фоновой работы из трея.

## Лицензия

Распространяется по лицензии **MIT** — полный текст в файле [LICENSE](LICENSE).

```
MIT License

Copyright (c) 2026 Эздыев Саид Махмадович

Permission is hereby granted, free of charge, to any person obtaining a copy
of this software and associated documentation files (the "Software"), to deal
in the Software without restriction, including without limitation the rights
to use, copy, modify, merge, publish, distribute, sublicense, and/or sell
copies of the Software, and to permit persons to whom the Software is
furnished to do so, subject to the following conditions:

The above copyright notice and this permission notice shall be included in all
copies or substantial portions of the Software.

THE SOFTWARE IS PROVIDED "AS IS", WITHOUT WARRANTY OF ANY KIND, EXPRESS OR
IMPLIED, INCLUDING BUT NOT LIMITED TO THE WARRANTIES OF MERCHANTABILITY,
FITNESS FOR A PARTICULAR PURPOSE AND NONINFRINGEMENT. IN NO EVENT SHALL THE
AUTHORS OR COPYRIGHT HOLDERS BE LIABLE FOR ANY CLAIM, DAMAGES OR OTHER
LIABILITY, WHETHER IN AN ACTION OF CONTRACT, TORT OR OTHERWISE, ARISING FROM,
OUT OF OR IN CONNECTION WITH THE SOFTWARE OR THE USE OR OTHER DEALINGS IN THE
SOFTWARE.
```
