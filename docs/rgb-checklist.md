# LumaPair 2.0.0-rc.6 · RGB test plan

[English](#english) · [Русский](#русский)

## English

**Hardware checks.** Begin when the person at the displays is ready. Record results separately for each setup.

1. **Offline first.** Run the GitLab Windows build and automated suite. The RGB fixtures use fake VCP responses, a controlled clock and synthetic layouts. Check the MSI upgrade rules for 1.5.0, 1.6.0, Previews 1–14, RC1–RC5. Check all 104 installation plans in both wizard languages. Verify file version `2.0.0.19` and the **2.0.0 RC6** label. The MSI upgrade condition must fit within 255 characters even with RC6 added for a stable upgrade. Keep the test build private.
2. **Baseline.** Record the display name, input, color mode and the actual RGB values in the monitor menu. Keep the laptop open, displays awake and monitor controls accessible. Use an extended desktop, SDR and matching brightness. Note any settings changed for the comparison so they can be restored.
3. **Read only.** Select **RGB** on the external display and return to **Fine tune RGB**. Check the default reference and swap it if a third screen is available. Check both light and dark themes, normal and mixed scaling, a narrow editor and a screen to the left of the primary. The two charts must show white and the same three gray levels. Moving sliders or clicking presets must leave the monitor unchanged.
4. **Preview one at a time.** Use the table below. After each trial, check the actual monitor menu against the recorded baseline. Confirm the reference display is unchanged. Record the appearance separately from the readback. A preset can have little visible effect on a low-resolution gain scale.
5. **Keep and recover.** With permission, keep one small adjustment, reopen the editor and recall the saved balance. Return to the exact baseline using the sliders or Neutral if it matches, preview and keep it. Reopen and verify the actual gains. If an earlier session already saved another balance, preserve it separately before overwriting it.
6. **Failure cases.** Start with simulated disconnect, sleep, external edits, a different color mode, a missing channel, failed storage and partial writes. Do not force a real disconnect during a write. If interrupted, restore the same connection and mode and inspect Previous RGB before any new preview.
7. **Regression.** After restoring color, confirm brightness sync, profile retention, service selection and wake behavior independently. Leave lid tests until someone can physically observe the display. Record actual results and any steps skipped.

| Preset | Expected draft relative to original R / G / B | Action |
| --- | --- | --- |
| Neutral | 100% / 100% / 100% | Preview disabled if identical to the device |
| Warm | 100% / 96% / 85% | Let 20 seconds elapse and wait for readback |
| Cool | 88% / 96% / 100% | Select Revert |
| Reading | 100% / 90% / 66% | Press Esc while previewing, then reopen |
| Fine tune | One step toward green or magenta | Close with × while previewing |

The percentages scale the original gains, with rounding to native units. They are not absolute slider positions. End with the actual starting values restored.

### Color Match scenarios

Run the offline fixtures before attempting a real phone session. Keep QR codes, network addresses, access keys and photographs out of logs, videos and test reports. Record the display models, operating systems, browser versions and observed result for each scenario.

| Scenario | Expected behavior |
| --- | --- |
| Manual fallback | With one display, verify manual controls without a QR session. With two displays and no suitable network, verify no listening socket. Return to manual controls and change the reference. Closing the editor clears the pending comparison. |
| Pixel sample | For solid patches 255, 192, 128 and 64 on an SDR desktop, compare the displayed HEX and RGB. Try negative coordinates, mixed DPI, the wrong screen and loss of focus. No display writes. |
| Profile pair | Inspect two known matrix profiles. Repeat with identical, missing, LUT-only and invalid files. Do not invent a white point from a D50 connection space. The estimate is a draft only. |
| Phone pairing | With two ready displays and a trusted network, click **RGB** once. Verify the QR code appears without selecting another tool. Try the system camera and gallery on Android and iOS, English and Russian, portrait and landscape. Check a stale code, a blocked connection, changing the reference, ending the session and expiration after ten minutes. |
| Windows correction | Simulate MS27GQ2K-i1 over HDMI in `05` and `0B`. Test a linear gamma table, the app’s saved table and an unrelated calibration. The last must block correction. Check the 65–100% limits. Only the selected display’s output should change. Verify no mode or RGB writes to the monitor. |
| Brightness on connection | Simulate a new monitor that is slow to respond. With the built-in source, expect a delayed retry and sync once ready. Reconnect at a different laptop brightness. Check the monitor’s curve, manual adjustment and limits. Respect disabled sync, pause, another source and workspace settings. No color transfer to a new display ID. |
| Match brightness after RGB | Close the RGB editor. Check the active source and synced receiver. Verify **Use the current level** selects the receiver’s reading at open. During each 90-second test, wait for readback and **Save this point**. Change source brightness between tests. Check low, medium and high points, interpolation, a cleared manual adjustment and unchanged RGB. |
| Confirmed levels | Replace one point and check the others survive. Test a conflicting point and a blocking limit. Try **Start over** and a different reference separately. Check that cancel and timeout preserve the old curve, while saving starts a new one. |
| Laptop keys after the shared slider | Test both automatic and pinned built-in sources with both screens synced. Move the shared slider. Ignore the app’s own WMI notification. Simulate a real change to 31% and expect the laptop to resume control. With a curve mapping 31% to 19% and a +4 adjustment, expect 23% before limits. Repeat without a WMI notification and check the 2-second poll, then 4 seconds after 30 seconds of stable battery operation. |
| Wake and delayed HDMI | Wake the laptop with a previously linked monitor that appears after the first scan. Check the source, calibration and effective target after the second scan. In adaptive mode a reset on the receiver must not make it the source. |
| Wheel at a limit | With a linked monitor at its configured maximum, scroll up on that monitor. Verify the laptop remains the source. Scroll down twice quickly and verify both steps count. |
| Keep the current source | Repeat with either display unlinked, an individual level, an active app or schedule rule, an active workspace, a pause or a previous external source. Verify no automatic switch to the laptop. |
| Correction recovery | Verify timeout restores the previous table. Require fresh readings before saving. With the RGB editor closed, simulate the built-in source and one synced HDMI monitor in Extend mode. Reset Windows to a linear table. At startup and separately on reconnect, expect one restoration of the saved correction for the same ID and mode. Check readback, unchanged hardware settings and no repeated write on refresh. |
| Skip automatic recovery | Simulate a new ID, changed mode, missing saved correction, interrupted preview, unrelated gamma table, correction already applied, third display, open RGB editor, pause, disabled sync, different source or active workspace. Expect no automatic write. With the original pair and a compatible reset, check **Saved balance** still loads the values for manual review. |
| Detection | Take one close-up per numbered display. Try a wrong color and verify the previous reading remains. Test two and three monitors. |
| Window visibility | While a QR session is active, minimize and restore the editor. Check that both charts remain visible, clicking either opens the controls, and ending or expiring the session releases the topmost windows. |
| Photo quality | Try a cropped or missing frame, duplicate frames, reflections, a dark patch, clipped highlights and an already accepted file. Rejected samples must leave the monitor unchanged. |
| Recovery | Try faint frames and warm or cool gray centers. Verify the order of the RGB samples. Try a central reflection and clipped highlights. Verify the reason appears above the photo, the send button is hidden and the gallery accepts the next photo. |
| Session options | Expand **Session options**. Verify the network selector with two adapters and **New QR code**. Check that the previous code stops working after a successful replacement. |
| Time before preview | Test 91, 90 and 89 seconds remaining with initial readings available. At 90 seconds or less, scan the new code on the phone and confirm the same readings are available before the trial. Verify there is time for both new photos and confirmation. |
| 1 · First photos | Check that the photo count matches the numbered screens. Open and close the readings after each close-up. Check **Captured №1, №2 · RGB** after two photos. Only **Compare on PC** sends the readings, three per screen in order. No gains change. |
| 2 · Try the colors | On the PC, expand **Color difference · RGB**. Verify the screen number and gains. Click **Try for 90 seconds**. Only the selected monitor changes. An already close match skips the trial. |
| 3 · Check the result | Wait for the countdown. Take two new photos, first #1 and then the current monitor. Tap **Check the new colors**. Only six readings are sent. The clock continues through the next step. |
| 4 · Choose on the PC | **Keep changes** appears only after a clear improvement. Check both **Revert** and a confirmed save in separate trials. Verify the outcome on both devices and the actual monitor gains. |
| Three screens | Start with #1, #2, #3. Select **Next screen** on the PC after #2. Verify the initial reading for #3 is reused. Only #1 and #3 need new photos for this trial. |
| Retake and rollback | Simulate drift of #1 and then of the adjusted display. Retake only the requested frame. Verify the other reading stays in place, the order is preserved, and late submissions cannot extend the timer. Check automatic restoration after exhausted retries, no clear improvement, expiry during capture and expiry before confirmation. Check the result on both devices and start **New comparison** without a new QR code. |
| Phone reconnect | Close the phone page during capture. After 30 seconds without contact, scan the same QR again. Verify the trial deadline is unchanged. After an interrupted session and confirmed rollback, start another comparison. |
| Simulated failures | Distinguish a rejected write, a failed profile save, failed verification with successful recovery and an unconfirmed restore. Check the specific instructions on both devices. Verify **Refresh** and the recovery entry if the previous values cannot be confirmed. |
| Finish | Test **Fine tune RGB** and **End session** separately. Both close the phone session and restore manual controls and comparison patches. Confirm the old QR code stops working. Reopen **Phone camera · QR** and check that a fresh session starts. Restore starting gains and Windows settings. Check service, profile and brightness rules separately. |

## Русский

**Проверки на оборудовании.** Начинайте, когда пользователь готов к проверке у экранов. Записывайте результаты отдельно для каждой конфигурации.

1. **Сначала без оборудования.** Запустить сборку Windows и автоматические тесты в GitLab. Сценарии RGB используют имитацию ответов монитора, управляемый таймер и виртуальные координаты. Проверить правила обновления MSI с версий 1.5.0, 1.6.0, Preview 1–14, RC1–RC5. Проверить 104 сценария установки на обоих языках мастера. Сверить версию файла `2.0.0.19` и надпись **2.0.0 RC6**. Условие обновления MSI должно укладываться в 255 символов даже при добавлении RC6 для перехода на стабильную версию. Оставить сборку приватной.
2. **Исходное состояние.** Записать модель, вход, режим цвета и фактические RGB из меню монитора. Оставить крышку открытой, экраны включёнными, кнопки монитора доступными. Для сравнения нужны расширенный рабочий стол, SDR и похожая яркость. Записать всё, что потребуется вернуть после проверки.
3. **Без записи.** Нажать **RGB** у внешнего экрана, затем **Точная настройка RGB**. Проверить выбор эталона, при наличии третьего экрана поменять эталон. Посмотреть на образцы в обеих темах, при разном масштабе, узком окне и расположении экрана слева. Должны появиться белое и три одинаковых серых поля на каждом экране. До предпросмотра ползунки и режимы не должны менять монитор.
4. **По одному режиму.** Пройти таблицу ниже. После каждого опыта сравнить фактические RGB с исходными, убедиться, что эталон не изменился. Отдельно записать впечатление от оттенка и цифры из меню. Если у монитора крупный шаг, разница может быть почти незаметной.
5. **Сохранение и возврат.** С разрешения пользователя сохранить небольшую поправку, открыть окно заново и выбрать сохранённый баланс. Выставить исходные значения ползунками или выбрать «Нейтральный», если цифры совпадают. Запустить предпросмотр и сохранить исходные настройки. Снова сверить меню монитора. Если в профиле уже был другой сохранённый баланс, заранее записать его.
6. **Сбои.** Проверить на имитации обрыв связи, сон, внешнее изменение RGB, смену режима, отсутствие канала, отказ хранилища и частичную запись. Не отключать реальный монитор во время записи. При прерывании восстановить подключение и режим, сверить «Прежние RGB» перед следующим предпросмотром.
7. **Смежные функции.** После возврата исходного цвета отдельно проверить синхронизацию яркости, сохранение профиля и службы, пробуждение. Крышку проверять в присутствии человека, который видит монитор. Записать результаты и пропущенные шаги.

| Режим | Доля от исходных R / G / B | Действие |
| --- | --- | --- |
| Нейтральный | 100% / 100% / 100% | Если значения уже стоят на мониторе, предпросмотр недоступен |
| Тёплый | 100% / 96% / 85% | Подождать 20 секунд и дождаться ответа монитора |
| Холодный | 88% / 96% / 100% | Нажать «Вернуть» |
| Чтение | 100% / 90% / 66% | Во время предпросмотра нажать Esc, затем снова открыть окно |
| Точная настройка | Один шаг в сторону зелёного или пурпурного | Закрыть окно крестиком во время предпросмотра |

Проценты умножаются на исходные значения каналов с округлением до шага монитора. В конце вернуть фактические исходные значения.

### Сценарии Color Match

Начать с автономных тестов. Не включать в отчёт, видео и журналы QR-коды, сетевые адреса, ключи подключения и фотографии. Для каждого сценария записать модели экранов, версии ОС и браузеров, наблюдаемое поведение.

| Сценарий | Что ожидаем |
| --- | --- |
| Возврат к ручной настройке | С одним экраном проверить ручное управление без сеанса с телефоном. С двумя экранами без подходящей сети проверить отсутствие открытого порта. Вернуться к ручной настройке и сменить эталон. Закрытие окна сбрасывает начатое сравнение. |
| Пипетка | На рабочем столе SDR сравнить HEX и RGB однородных полей 255, 192, 128 и 64. Попробовать отрицательные координаты, разный масштаб, чужой экран и потерю фокуса. Записей в монитор нет. |
| Профили | Сопоставить две известные матрицы, затем одинаковые профили, отсутствующий файл, профиль только с LUT и повреждённый файл. Служебная точка D50 не должна выдаваться за белый дисплея. Поправка остаётся в окне. |
| Подключение телефона | При двух готовых экранах и доступной доверенной сети один раз нажать **RGB**. QR-код появляется без дополнительных нажатий. Проверить камеру и галерею на Android и iOS, русский и английский, поворот кадра, старый QR-код, блокировку подключения, смену эталона, завершение сеанса и истечение десяти минут. |
| Коррекция в Windows | Имитировать MS27GQ2K-i1 по HDMI в режимах `05` и `0B`. Проверить линейную таблицу гаммы, сохранённую таблицу LumaPair и стороннюю калибровку. В последнем случае коррекция недоступна. Проверить границы 65–100 %. Меняется вывод только выбранного экрана. Команд смены режима и записи RGB в монитор нет. |
| Яркость при подключении | Имитировать новый монитор, который отвечает с задержкой. При встроенном источнике проверить повторный опрос и синхронизацию после готовности. Переподключить при другой яркости ноутбука. Проверить кривую монитора, поправку и ограничения. Сохранить отключение синхронизации, паузу, другой источник и настройки рабочего места. При новом идентификаторе цвет не переносится. |
| Подбор яркости после RGB | Закрыть окно RGB. Проверить активный источник и синхронизацию монитора. Кнопка **Использовать текущий уровень** выбирает яркость монитора на момент открытия окна. Во время каждой 90-секундной пробы дождаться подтверждения монитора и нажать **Сохранить точку**. Между пробами менять яркость источника. Проверить низкий, средний и высокий уровни, расчёт между ними, сброс ручной поправки и неизменность RGB. |
| Проверенные уровни | Уточнить одну точку и проверить сохранность остальных. Проверить конфликт точек и ограничение яркости. Отдельно проверить **Начать заново** и смену эталона. При отмене и по истечении времени прежняя кривая сохраняется, при сохранении точки начинается новая. |
| Клавиши ноутбука после общего ползунка | Проверить автоматический выбор и явное назначение встроенного источника при синхронизации обоих экранов. Передвинуть общий ползунок. Событие WMI от самой программы не меняет источник. Имитировать изменение яркости клавишами до 31 %. Ноутбук снова становится источником. При калибровке 31 % → 19 % и поправке +4 цель до ограничений равна 23 %. Без события WMI проверить опрос раз в 2 секунды, после 30 секунд стабильной работы от батареи — раз в 4 секунды. |
| Выход из сна и задержка HDMI | Подключённый ранее монитор появляется после первой проверки. После повторного обнаружения сверьте источник, калибровку и итоговую яркость. В адаптивном режиме сброс яркости монитора не должен передать ему управление. |
| Колесо мыши на пределе | Установите для монитора верхнюю границу яркости. На этой границе прокрутите колесо вверх над монитором. Источником должен остаться ноутбук. Быстро прокрутите на два шага вниз и проверьте, что учтены оба шага. |
| Сохранение источника | Повторить при отключённой синхронизации одного из экранов, индивидуальном уровне, активном правиле для приложения или расписании, рабочем месте, паузе и прежнем внешнем источнике. Автоматического переключения на ноутбук нет. |
| Возврат коррекции | Проверить возврат прежней таблицы по таймеру. До повторного замера сохранение недоступно. При закрытом окне RGB имитировать расширенный рабочий стол со встроенным источником и одним синхронизируемым монитором по HDMI. Сбросить таблицу гаммы Windows до линейной. При запуске и отдельно при переподключении проверить однократный возврат сохранённой коррекции для того же идентификатора и режима. Сверить таблицу и неизменность настроек монитора. Обновление списка не вызывает повторной записи. |
| Пропуск автовосстановления | Проверить новый идентификатор, другой режим, отсутствие сохранённой коррекции, прерванную пробу, стороннюю или уже восстановленную таблицу, третий экран, открытое окно RGB, паузу, отключённую синхронизацию, другой источник и активное рабочее место. Автоматической записи нет. Для исходной пары после сброса таблицы проверить загрузку значений кнопкой **Сохранённый баланс**. |
| Автоопределение | По одному крупному снимку каждого экрана, сначала № 1. Проверить два и три экрана. При ошибке цвета предыдущий замер должен сохраниться. |
| Видимость окон | Во время сеанса с QR-кодом свернуть редактор и вернуть его. Оба образца остаются видны. Щелчок по любому из них возвращает редактор. После завершения сеанса вручную или по тайм-ауту закрепление снимается. |
| Качество фото | Проверить обрезанную или отсутствующую рамку, лишние мишени, блики, тень, пересвет и повторную отправку того же файла. Отклонённый замер не меняет монитор. |
| Повторный поиск | Проверить бледные рамки, тёплый и холодный оттенок серого и порядок образцов RGB. Добавить блик в центре или пересвет. Проверить, что причина отказа видна над фото, кнопка отправки скрыта и можно выбрать другой снимок в галерее. |
| Параметры сеанса | Раскрыть **Параметры сеанса**. Проверить выбор сети при двух адаптерах и кнопку **Новый QR-код**. После успешной замены старый код перестаёт работать. |
| Время до пробы | После первых замеров проверить остаток времени 91, 90 и 89 секунд. При остатке 90 секунд или меньше отсканировать новый код. Проверить, что замеры сохранились и на повторную съёмку и подтверждение есть полные 90 секунд. |
| 1 · Первые снимки | Число снимков совпадает с числом пронумерованных экранов. После каждого кадра раскрыть и свернуть замеры. После двух кадров проверить подпись **Снято №1, №2 · RGB**. Только по кнопке **Сравнить на компьютере** уходят тройки RGB в порядке номеров. Настройки монитора не меняются. |
| 2 · Проба цвета | На ПК раскрыть **Разница в цвете · RGB**, проверить номер монитора и значения. Нажать **Попробовать на 90 секунд**. Меняется только выбранный монитор. Если цвета уже близки, проба пропускается. |
| 3 · Повторная съёмка | Дождаться отсчёта. Снова снять сначала № 1, затем текущий монитор. Нажать **Проверить новые цвета**. Уходят ровно шесть значений. На следующем шаге отсчёт продолжается. |
| 4 · Выбор на компьютере | Кнопка **Сохранить изменения** появляется только при заметном улучшении. В отдельных пробах проверить **Вернуть** и подтверждённое сохранение. Сверить результат на обоих устройствах и фактические RGB монитора. |
| Три экрана | Снять № 1, № 2, № 3. После № 2 нажать **Следующий экран** на ПК. Проверить, что для № 3 используется первый замер. При проверке на № 3 заново нужны только № 1 и № 3. |
| Пересъёмка и возврат | Изменить показания № 1, затем настраиваемого экрана. Переснять только указанный экран. Второй замер и порядок сохраняются, поздняя отправка не продлевает отсчёт. Проверить автоматический возврат при исчерпании повторов, слабом улучшении, истечении времени съёмки и подтверждения. Сверить результат на двух устройствах и начать **Новое сравнение** без нового QR-кода. |
| Повторное подключение телефона | Закройте страницу на телефоне во время съёмки. Через 30 секунд без связи повторно отсканируйте тот же код. Проверьте, что время пробы не продлилось. Прервите сеанс, дождитесь подтверждённого возврата цветов и начните новое сравнение. |
| Сбои на имитации | Проверить отказ монитора, ошибку сохранения профиля, неудачную проверку с успешным возвратом и неподтверждённый возврат. Сверить подсказки на обоих устройствах. Если прежние значения не подтверждены, проверить **Обновить** и запись о восстановлении. |
| Завершение | По отдельности проверить **Точная настройка RGB** и **Завершить сеанс**. Обе кнопки закрывают сеанс с телефоном и возвращают ручное управление и образцы. Старый QR-код перестаёт работать. Снова нажать **Камера телефона · QR** и проверить новый сеанс. Вернуть исходные RGB и настройки Windows. Отдельно проверить службу, профиль и правила яркости. |
