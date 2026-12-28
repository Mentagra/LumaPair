## LumaPair 1.6.0 · RGB balance and Color Match

[Windows installer · 332 KiB](https://github.com/Mentagra/LumaPair/releases/download/v1.6.0/LumaPair-1.6.0-x64.msi) · [Portable EXE · 512.5 KiB](https://github.com/Mentagra/LumaPair/releases/download/v1.6.0/LumaPair.exe) · [SHA-256](https://github.com/Mentagra/LumaPair/releases/download/v1.6.0/SHA256SUMS.txt) · [User guide](https://github.com/Mentagra/LumaPair/blob/v1.6.0/docs/guide.en.md)

If white looks warmer on one monitor, open **Screens → RGB** beside the external display. Choose a reference screen and compare the same white and gray patches side by side. Only the selected external monitor receives RGB adjustments.

### Match colors by eye

- Choose **Neutral**, **Warm**, **Cool** or **Reading**. Fine-tune each channel with sliders or adjust the tint in small steps.
- Select **Preview for 20 seconds** to try the draft on the monitor. Select **Keep changes** to confirm. **Revert**, closing the editor or letting the timer expire asks LumaPair to restore the previous values.
- The original and saved balances stay on this PC, separate from brightness profiles. If a preview is interrupted, reconnect the display in the same color mode, select **Refresh** and check **Previous RGB**. LumaPair never applies RGB automatically at startup or reconnection.

### Color Match

- **Phone camera (experimental).** Scan the QR code and fit both colored frames fully in one photo. The phone identifies the pink reference frame and turquoise target frame, then samples their gray centers. If detection fails, it retries and shows guidance. Click either chart on the PC to return to the controls.
- **Before and after.** Check the markers and tap **Send RGB values to the PC**. Review the suggested correction on the PC, start a **45-second preview**, then take a fresh photo from the same position and send the new readings. A clear improvement unlocks **Keep changes**. Otherwise LumaPair tries to restore the previous gains.
- **Eyedropper.** Compare the RGB and HEX values of two digital pixels. Identical pixel values can look different on different panels.
- **ICC profiles.** Compare the white points of the Windows display profiles. When both provide sufficient data, try a small correction with the standard preview. The profiles stay unchanged.

**Privacy.** The browser processes photos on your phone and sends six numbers with a session key when you confirm. The local HTTP connection is unencrypted. Use a trusted private network and keep the QR code private. Sessions expire after ten minutes. The phone page supports English and Russian.

**Compatibility.** The monitor must expose all three RGB gains over DDC/CI. Some monitors require a custom color mode. Phone processing, lighting and reflections can affect the estimate. For accurate measurements, use a colorimeter.

**Upgrade.** Quit LumaPair from the tray, run the MSI over your current installation and reopen LumaPair from Start. Your settings carry over. Keep the service selected if you use it.

Windows 10/11 x64 with .NET Framework 4.8. The downloads are unsigned. [Verify the files](https://github.com/Mentagra/LumaPair/blob/v1.6.0/SECURITY.md#checking-downloads).

---

## LumaPair 1.6.0 · Баланс RGB и Color Match

[Установщик Windows · 332 КиБ](https://github.com/Mentagra/LumaPair/releases/download/v1.6.0/LumaPair-1.6.0-x64.msi) · [EXE без установки · 512,5 КиБ](https://github.com/Mentagra/LumaPair/releases/download/v1.6.0/LumaPair.exe) · [SHA-256](https://github.com/Mentagra/LumaPair/releases/download/v1.6.0/SHA256SUMS.txt) · [Руководство](https://github.com/Mentagra/LumaPair/blob/v1.6.0/docs/guide.ru.md)

Если белый цвет на одном экране кажется теплее, откройте **Экраны → RGB** у внешнего монитора. Выберите эталонный экран и сравните одинаковые белые и серые поля. Настройки RGB изменятся только на выбранном внешнем мониторе.

### Подбор на глаз

- Выберите режим **Нейтральный**, **Тёплый**, **Холодный** или **Чтение**. Настройте каналы ползунками или меняйте оттенок небольшими шагами.
- Нажмите **Предпросмотр на 20 с**, чтобы попробовать новые значения на мониторе. Для подтверждения нажмите **Сохранить изменения**. При нажатии **Вернуть**, закрытии редактора или по истечении времени LumaPair попытается восстановить прежние значения.
- Исходный и сохранённый баланс остаются на этом компьютере отдельно от профилей яркости. Если предпросмотр прервался, подключите монитор в прежнем цветовом режиме, нажмите **Обновить** и проверьте **Прежние RGB**. При запуске и переподключении LumaPair не меняет RGB автоматически.

### Color Match

- **Камера телефона (экспериментально).** Отсканируйте QR-код и снимите обе цветные рамки целиком в одном кадре. Телефон найдёт малиновую рамку эталона и бирюзовую рамку настраиваемого экрана, затем измерит серые поля в центре. При сбое он повторит поиск и покажет подсказку. Чтобы вернуться к настройкам, нажмите на любую рамку на ПК.
- **Сравнение до и после.** Проверьте метки и нажмите **Отправить значения RGB на ПК**. На компьютере оцените поправку и запустите **Предпросмотр на 45 секунд**. С того же места сделайте новый снимок и отправьте повторный замер. При заметном улучшении станет доступна кнопка **Сохранить изменения**. Иначе LumaPair попытается вернуть прежние значения.
- **Пипетка.** Сравните значения RGB и HEX двух цифровых пикселей. Даже при одинаковых числах цвет может выглядеть по-разному.
- **Профили ICC.** Сравните точки белого в профилях экранов Windows. Если в обоих профилях хватает данных, можно попробовать небольшую поправку в обычном предпросмотре. Профили останутся без изменений.

**Конфиденциальность.** Браузер обрабатывает снимки на телефоне и по вашей команде отправляет на компьютер шесть чисел с ключом сеанса. Локальное соединение HTTP работает без шифрования. Используйте доверенную частную сеть и никому не передавайте QR-код. Сеанс завершается через десять минут. Страница на телефоне доступна на русском и английском языках.

**Совместимость.** Монитор должен поддерживать управление всеми тремя каналами RGB через DDC/CI. На некоторых моделях нужно включить пользовательский режим цвета. На оценку влияют освещение, блики и обработка снимка телефоном. Для точных измерений понадобится колориметр.

**Как обновиться.** Выйдите из LumaPair через трей, запустите MSI поверх текущей версии и откройте приложение из меню «Пуск». Настройки сохранятся. Если используете службу, оставьте её включённой в мастере.

Для Windows 10/11 x64 с .NET Framework 4.8. У файлов нет цифровой подписи издателя. [Как проверить файлы](https://github.com/Mentagra/LumaPair/blob/v1.6.0/SECURITY.md#проверка-файлов).
