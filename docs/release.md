# LumaPair 2.0.0 · Match brightness across the range

[Installer · 412 KiB](https://github.com/Mentagra/LumaPair/releases/download/v2.0.0/LumaPair-2.0.0-x64.msi) · [Portable · 703.5 KiB](https://github.com/Mentagra/LumaPair/releases/download/v2.0.0/LumaPair.exe) · [SHA-256](https://github.com/Mentagra/LumaPair/releases/download/v2.0.0/SHA256SUMS.txt) · [Русский](#русский)

**Unsigned files.** Windows may show an unknown publisher warning. [Check the SHA-256 hash](https://github.com/Mentagra/LumaPair/blob/v2.0.0/SECURITY.md#checking-downloads) before opening either file.

Two screens can look alike at your desk in the afternoon and drift apart when you turn the brightness down at night. LumaPair can now remember the monitor level you prefer at several points on the laptop’s brightness scale.

## Set up a pair

1. On **Screens**, choose the laptop display as the source. Enable **Sync** for the external monitor and select **Match brightness** under its name.
2. Select **Test for 90 seconds**. Keep the laptop level steady and adjust the monitor until the light gray bars look alike. Click **Save this point**.
3. Use the laptop keys to change the source level and repeat. Try low, medium and high brightness. LumaPair calculates intermediate levels from the points you save.

The percentages can differ even when the screens look equally bright. **Level** shows the monitor’s reading. **Set to** lets you choose a target percentage while keeping sync on. The comparison is visual. It doesn’t measure nits.

## Compare colors with a phone

On a trusted network, open **Screens → RGB**. With two ready displays in Extend mode, a QR code opens automatically. Photograph each numbered frame separately, starting with the pink reference. During the 90-second trial, take two new photos and review the result on the PC before saving.

The pictures stay on the phone. The local page exchanges RGB readings and session data over unencrypted HTTP. Keep the QR code private. Camera processing affects the comparison. For precision work, use a colorimeter.

## Install or update

Windows 10 or 11 x64 with .NET Framework 4.8. Enable DDC/CI on the external monitor. Hardware RGB adjustments need separate gain controls.

Finish any active trials and choose **Quit** from the tray in each Windows session. Leave the previous installation in place. Open `LumaPair-2.0.0-x64.msi`, choose whether to use the Windows service and approve the administrator prompt for installation on all accounts. Open LumaPair from Start and check your source and sync settings.

For standalone use, choose `LumaPair.exe`. Check the download against `SHA256SUMS.txt` from this release.

**Test coverage.** Upgrade, restart and sign-in scenarios were tested on Windows Server. Compatibility with individual panels, cameras and laptop keys varies. This build has not completed physical hardware acceptance or interactive Windows 10/11 setup testing.

[User guide](https://github.com/Mentagra/LumaPair/blob/v2.0.0/docs/guide.en.md) · [Report a problem](https://github.com/Mentagra/LumaPair/issues)

---

## Русский

[Установщик · 412 КиБ](https://github.com/Mentagra/LumaPair/releases/download/v2.0.0/LumaPair-2.0.0-x64.msi) · [Без установки · 703,5 КиБ](https://github.com/Mentagra/LumaPair/releases/download/v2.0.0/LumaPair.exe) · [SHA-256](https://github.com/Mentagra/LumaPair/releases/download/v2.0.0/SHA256SUMS.txt)

**Файлы без цифровой подписи.** Windows может предупредить о неизвестном издателе. Перед запуском [проверьте SHA-256](https://github.com/Mentagra/LumaPair/blob/v2.0.0/SECURITY.md#проверка-файлов).

### Подбор яркости на нескольких уровнях

Днём ноутбук и монитор могут выглядеть одинаково яркими. А вечером после нажатия клавиши яркости один из них начинает слепить. Теперь LumaPair запоминает, какой уровень монитора вы подобрали для разной яркости ноутбука.

### Как настроить пару экранов

1. На вкладке **Экраны** выберите экран ноутбука источником. Включите **Синхронизацию** для внешнего монитора и нажмите **Подобрать яркость** под его названием.
2. Нажмите **Проба на 90 секунд**. Оставьте яркость ноутбука без изменений и двигайте ползунок монитора, пока светло-серые полосы не станут одинаково яркими. Нажмите **Сохранить точку**.
3. Измените яркость клавишами ноутбука и повторите сравнение. Попробуйте низкую, среднюю и высокую яркость. Промежуточные значения LumaPair рассчитает по сохранённым точкам.

Даже если экраны выглядят одинаково яркими, проценты могут различаться. В столбце **Уровень** видно показание монитора. В столбце **Вручную** можно выбрать желаемый процент и оставить синхронизацию включённой. Яркость подбирают на глаз. Программа не измеряет её в нитах.

### Как сравнить оттенки с помощью телефона

Подключитесь к доверенной сети и откройте **Экраны → RGB**. Когда на расширенном рабочем столе готовы два экрана, QR-код появится автоматически. Снимите каждую рамку отдельно по порядку, начиная с малиновой рамки эталона. За 90 секунд пробы сделайте два новых снимка и оцените результат на компьютере перед сохранением.

Фотографии остаются на телефоне. Страница обменивается с компьютером значениями RGB и данными сеанса по локальному HTTP без шифрования. Никому не показывайте QR-код. Обработка фото камерой влияет на результат. Для точной работы с цветом используйте колориметр.

### Установка и обновление

Нужны Windows 10 или 11 x64 и .NET Framework 4.8. Включите DDC/CI в меню монитора. Для аппаратной настройки RGB нужна отдельная регулировка трёх каналов.

Завершите пробы и выберите **Выйти** в меню значка LumaPair у часов во всех сеансах Windows. Оставьте прежнюю версию установленной. Запустите `LumaPair-2.0.0-x64.msi`, выберите, нужна ли служба Windows, и подтвердите установку для всех пользователей с правами администратора. Откройте LumaPair из меню «Пуск» и проверьте источник яркости и синхронизацию.

Для запуска без установки выберите `LumaPair.exe`. Сверьте контрольную сумму скачанного файла с `SHA256SUMS.txt` из этого выпуска.

**Что проверено.** Обновление, перезагрузку и вход пользователей проверили на Windows Server. Работа с конкретными мониторами, камерами и клавишами зависит от оборудования. Физические испытания этой сборки и проверка мастера на Windows 10 и 11 ещё не завершены.

[Руководство](https://github.com/Mentagra/LumaPair/blob/v2.0.0/docs/guide.ru.md) · [Сообщить о проблеме](https://github.com/Mentagra/LumaPair/issues)
