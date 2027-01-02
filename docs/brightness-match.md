# LumaPair 2.0.0 · Match brightness / Подбор яркости

[English](#match-brightness) · [Русский](#как-сравнить) · [User guide](guide.en.md#calibrate-a-display) · [Руководство](guide.ru.md#калибровка-экрана)

## Match brightness

Choose a physical reference under **Brightness source** and enable **Sync** on the receiving display. Set the reference to a familiar level, click **Match brightness** under the receiving display and select **Test for 90 seconds**. Adjust the receiver until the centers of the light gray bars look equally bright. Once the monitor confirms the requested level, select **Save this point**. This clears the receiver's manual adjustment. Cancel, Esc or timeout returns control to normal sync.

Use the usual brightness keys between trials. Reopen **Match brightness** at low, middle and high levels, for example 25, 50 and 75%. Include any other level you often use. Only saved matches appear under **Confirmed levels**. LumaPair interpolates between them and preserves points between the five manual controls. A hardware maximum leaves no room for a further increase. If a software limit prevents a match, remove it before saving. A nearby value may work if the monitor uses discrete steps.

The initial estimate uses full-frame white ratings and the current Windows RGB ramps. With missing or unreliable data the first trial starts at the actual display level. Use **Start over** after changing the picture mode or RGB. A different physical reference temporarily disables the existing curve until the original reference returns. Saving for a new reference replaces the old points, as does saving changes to the five manual controls. Keep a profile backup before changing your calibration.

### Why the percentages differ

A percentage describes a control setting. Two displays can have different brightness ranges and respond differently to the same change. At low settings the laptop may look brighter, and at high settings the monitor may look brighter. Adjust RGB and the picture mode before comparing. The visual comparison does not measure nits.

LumaPair saves up to 101 confirmed pairs for a receiving display. Below the first point it scales the starting estimate. Between points it uses straight lines and rounds to a whole percent. Above the last point it follows the remaining range toward 100%. The display’s limits and temporary caps still apply.

### After an interruption

Reconnect the original source and leave both displays awake for a fresh reading. An expired trial, a changed source or an unconfirmed reading prevents saving a point. If the monitor becomes the source, set its brightness deliberately or select another source. A change to a different display does not confirm the interrupted trial.

If the profile cannot be saved, check that your Windows account can write its settings. Keep only one running copy for that account. Press **F5** in the main window, wait at least three seconds, then restart LumaPair and check the curve and manual adjustment. Leave the recovery records intact until the values are confirmed.

## Почему одинаковые проценты выглядят по-разному

Процент задаёт положение регулятора. Ноутбук и внешний монитор могут иметь разные минимумы, максимумы и зависимости яркости от положения регулятора. Это справедливо и для двух новых экранов. На низком уровне ярче может оказаться один экран, а на высоком — другой. Один сдвиг на весь диапазон может ухудшить совпадение на другом конце шкалы.

Цвет тоже влияет на результат. Если таблица Windows уменьшает все три канала, белое поле темнеет даже при неизменной подсветке. Реальный результат зависит от панели, режима изображения и условий просмотра. Показания регуляторов и фото с телефона не заменяют измеритель яркости.

## Как сравнить

1. Сначала выберите обычный режим изображения и закончите настройку RGB. Включите расширение рабочего стола. В разделе **Экраны** установите в качестве источника нужный экран и включите синхронизацию целевого монитора. Выберите на источнике уровень, при котором обычно работаете.
2. Под названием целевого экрана нажмите **Подобрать яркость**. При первом запуске можно выбрать **Использовать текущий уровень**. После сохранения точек окно предлагает уровень по вашей кривой. Вверху показаны проценты до и после подбора. В таблице внизу первая строка относится к источнику, вторая показывает расчёт для монитора.
3. Нажмите **Проба на 90 секунд**. Смотрите с обычного места на середину светло-серых полос. Сравните также белые поля. Ползунком подберите яркость монитора. Во время пробы оставьте яркость источника неизменной.
4. Когда монитор подтвердит уровень и полосы будут выглядеть одинаково, нажмите **Сохранить точку**. В выбранной паре изменится только точка для текущей яркости источника. При первом сохранении новая кривая заменит прежнюю, ручная поправка обнулится. Синхронизация, цвет и заданный диапазон сохранятся. Отмена, Esc или тайм-аут вернут управление обычной синхронизации.
5. Измените яркость ноутбука клавишами и снова откройте **Подобрать яркость**. Проверьте хотя бы низкий, средний и высокий уровни. Например, выберите 25, 50 и 75 %, а затем добавьте привычный рабочий уровень. Подойдут и другие проценты. В списке **Проверенные уровни** видны только сохранённые пары.
6. Если монитор не подтвердил выбранный процент, попробуйте соседнее значение. Если с повышением яркости источника требуется снижать яркость монитора, повторите сравнение в тех же условиях. Программа отклонит противоречащую точку. Если ограничение питания или диапазона помешало сравнению, снимите его перед повторной пробой.
7. После смены RGB или режима монитора выберите **Начать заново**. Прежние точки исчезнут из профиля только при сохранении новой. При смене физического источника LumaPair временно отключит кривую другого эталона. Верните исходный экран, чтобы снова использовать её, или сохраните новую калибровку. Общий ползунок и правила используют сохранённую кривую монитора.
8. Нажмите процент монитора в столбце **Уровень** и выберите **Калибровка яркости**, чтобы увидеть график. Ручная правка пяти узлов с последующим сохранением заменяет проверенные точки. Просмотр графика их сохраняет.

## Расчёт и ограничения

LumaPair сопоставляет активные выходы Windows с идентификаторами адаптера и дисплея. Для двух SDR-экранов приложение читает заявленный максимум сплошного белого и проверяет таблицы RGB. Общий максимум белого отличается от пиковой яркости небольшого HDR-участка. Если данных нет, активен HDR, привязка неоднозначна или таблица не распознана, визуальная настройка начинается с фактического уровня монитора. Фоновое изменение всех профилей при обновлении отключено.

Начальная оценка учитывает отношение двух максимумов с поправкой на относительную яркость белого в sRGB. Коэффициент ограничен диапазоном 0,4–2,5. Для встроенного экрана используется приближённая квадратичная зависимость, для внешнего — линейная. Это предположения для первой пробы.

LumaPair хранит до 101 проверенной пары для каждого приёмника. Ниже первой точки LumaPair масштабирует начальную оценку. Между подтверждениями приложение проводит прямые отрезки и округляет результат до процента. Выше последней точки расчёт идёт к 100 % с запасом до конца шкалы. Если при сравнении уже выбран максимум монитора, дальнейшего запаса нет. Для более близкого совпадения уменьшите яркость источника. Диапазон и временные ограничения применяются отдельно.

После обновления прежние кривые продолжают действовать. По пяти узлам нельзя надёжно восстановить, какие уровни пользователь проверял лично. Сохраните резервную копию профиля перед изменением калибровки.

### Если проба прервалась

Подключите исходный экран и дождитесь чтения яркости обоих дисплеев. Если настраиваемый монитор стал источником, выставьте на нём нужную яркость или выберите другой источник. Изменение яркости соседнего монитора не подтверждает прерванную пробу. При смене источника, истечении времени или неподтверждённом показании LumaPair не сохранит точку.

Если профиль не сохранился, проверьте доступ к настройкам Windows. Оставьте для своей учётной записи только одну работающую копию LumaPair. В главном окне нажмите **F5**, подождите не менее трёх секунд, перезапустите приложение и сверьте кривую и ручную поправку. Не удаляйте записи восстановления вручную.

## Источники и реализация

- [Windows DisplayMonitor](https://learn.microsoft.com/en-us/uwp/api/windows.devices.display.displaymonitor) описывает характеристики дисплеев и максимальную яркость белого на весь экран.
- [Управление яркостью в Windows](https://learn.microsoft.com/en-us/windows-hardware/design/device-experiences/sensors-adaptive-brightness) объясняет перевод процентов в яркость.
- [Относительная яркость sRGB](https://www.w3.org/WAI/WCAG22/Understanding/focus-appearance#dfn-relative-luminance) задаёт веса каналов и линеаризацию.
- [Чтение данных](../src/Hardware/BrightnessFacts.cs), [расчёт](../src/App/BrightnessFit.cs), [проверки](../tests/BrightnessFitTests.cs).
