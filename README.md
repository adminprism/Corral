Corral keeps the real Windows 11 desktop icons inside translucent areas. Download `Corral-Setup.exe` from the Releases page of this repository, run it, and open Corral from the Start menu.

![Области на рабочем столе](docs/images/areas.png)

![Заголовки Programs, Documents и Trading](docs/images/areas-top.png)

![Развёрнутая область Programs](docs/images/areas-open.png)

## Установка

Нужна 64-битная Windows 11. Отдельный .NET ставить не нужно.

1. Скачайте `Corral-Setup.exe` со страницы Releases.
2. Запустите его. Права администратора не нужны: программа ставится в `%LocalAppData%\Programs\Corral`.
3. В меню «Пуск» появляется ярлык Corral.

Удаление — через «Параметры → Приложения». Файлы программы удаляются, а раскладка в `%AppData%\Corral` остаётся.

Установщик не включает автозапуск. Его задаёт флажок «Запускать вместе с Windows» в настройках, и он записывается только после кнопки «Готово».

## Как пользоваться

Значок Corral находится у часов. Правый щелчок по нему открывает меню: новая область, окно папки, скрытие окон, раскладки, настройки и руководство.

Новую область можно создать и правым жестом по пустому столу. Короткий щелчок правой кнопкой открывает меню Windows.

В настройках сразу применяются темы, цвет, углы, рамка, непрозрачность, сворачивание, осветление, язык и тёмная тема. Тёмная тема меняет окна программы и не меняет цвет областей.

## Сборка из исходников

Нужны .NET SDK 8 и Inno Setup 6.

```
dotnet publish src/Corral/Corral.csproj -c Release -r win-x64 --self-contained true -p:Platform=x64
& "$env:LOCALAPPDATA\Programs\Inno Setup 6\ISCC.exe" installer/Corral.iss
```

Если `iscc` уже есть в PATH, вторая команда может быть просто `iscc installer/Corral.iss`.

Готовый установщик появляется в `installer/output/Corral-Setup.exe`.
