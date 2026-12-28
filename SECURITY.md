# Security · Безопасность

## Reporting a vulnerability

If you find a security issue in LumaPair, please contact **Anton Tsukanov (Mentagra)** privately at [anton.tsu@gmail.com](mailto:anton.tsu@gmail.com). Use the subject `LumaPair security`. Include the app version, Windows version, installation mode and the minimum steps to reproduce the issue. Please remove personal data, machine names, device serial numbers and credentials.

Keep exported JSON profiles private. They can contain display identifiers, executable names, schedules and workspace names. Keep sensitive reports out of public issues. For ordinary display problems, use [Issues](https://github.com/Mentagra/LumaPair/issues/new/choose).

## Checking downloads

Get the MSI, EXE and `SHA256SUMS.txt` from the [same release](https://github.com/Mentagra/LumaPair/releases/tag/v1.5.0). The files in 1.5.0 do not have an Authenticode publisher signature. In the folder containing the download, run the appropriate command in PowerShell and compare the hash with the matching file name in the manifest.

```powershell
Get-FileHash .\LumaPair-1.5.0-x64.msi -Algorithm SHA256
Get-FileHash .\LumaPair.exe -Algorithm SHA256
```

If the hash differs, stop and download again. A matching hash checks file integrity against the manifest. It does not authenticate the publisher independently.

## Как сообщить об уязвимости

Напишите **Антону Цуканову (Mentagra)** на [anton.tsu@gmail.com](mailto:anton.tsu@gmail.com) с темой `LumaPair security`. Укажите версии приложения и Windows, способ установки и минимальные шаги для воспроизведения. Удалите личные данные, имена компьютеров, серийные номера и данные доступа.

Храните экспортированный JSON-профиль в закрытом месте. Он может содержать идентификаторы экранов, имена EXE-файлов, расписание и названия рабочих мест. Пожалуйста, не публикуйте подробности уязвимости в открытых обсуждениях. О проблемах с управлением экранами можно написать в [Issues](https://github.com/Mentagra/LumaPair/issues/new/choose).

## Проверка файлов

Скачайте MSI или EXE и файл `SHA256SUMS.txt` из [одного выпуска](https://github.com/Mentagra/LumaPair/releases/tag/v1.5.0). В версии 1.5.0 у файлов нет цифровой подписи издателя. Откройте PowerShell в папке загрузки, выполните подходящую команду выше и сравните результат со строкой нужного файла в списке.

При несовпадении скачайте файл заново. Совпадение подтверждает целостность относительно списка. Само по себе оно не подтверждает личность издателя.
