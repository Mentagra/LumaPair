# LumaPair on GitHub Pages

Run from the repository root using Node.js 22 or later and the GitHub CLI. No npm dependencies. Choose a clean output directory.

```sh
gh api repos/Mentagra/LumaPair/releases/latest > release.json
node site/build.mjs release.json _site
node site/test.mjs release.json _site
node site/test-versions.mjs
node site/test-approval.mjs
```

Only the files selected by the builder go into the Pages artifact. The default page is English. A Russian browser opens `ru/` unless a visitor has chosen English. No analytics scripts run on the site.

The six guides for 1.6 and later are published at `guides/<slug>/` and `ru/guides/<slug>/`. Keep slugs stable. The builder adds both versions to the sitemap, the home pages and the related guides. Running `test.mjs` also tests guide links, screenshots, metadata and language selection.

Use the unmodified public GitHub response for deployment. Stable 1.6 keeps its own one-photo instructions and illustration. Stable 2.0 uses `release-2.mjs`, `guides-2.mjs` and the separate-photo walkthrough. Its release needs the correct public tag URL and a publication timestamp. Both versions require uploaded assets with distinct SHA-256 digests. The links to the user guide, download checks and terms point to files at the release tag.

The EXE and MSI for 2.0.0 are unsigned. The site discloses this next to the download buttons. SHA-256 checks integrity against the release. It cannot authenticate the publisher. Review the notice, the approved version in `approved-release.mjs` and the tests when preparing the next release.

`test-versions.mjs` exercises both render paths, including rejection cases. It generates disposable data and output under the OS temporary directory, never in the deployment artifact. Its event tests use a small DOM model. Check narrow screens, keyboard navigation, the keep and revert paths and both languages in a browser before deploying. Replace older UI captures with approved screenshots when available.

The Pages workflow validates site changes on pull requests and pushes to main. Deployment requires a separate manual run on main. Keep credentials and test data out of the output directory.

1. Verify the four public downloads against the approved release files. Check the exact release commit, source ZIP, installer contents and the three entries in `SHA256SUMS.txt`.
2. Run Pages on main with `tag` set to `v2.0.0`, `commit` set to the tag’s full commit SHA and the independently verified SHA-256 values for `msi`, `exe`, `source` and `manifest`. The last value is the hash of `SHA256SUMS.txt` itself. Use 64 hexadecimal digits per hash.
3. Check all three jobs. The workflow rechecks the release before deploying and compares the public files with the build afterward. Inspect the English and Russian pages, including downloads, verification instructions and release notes.

[Onest](https://github.com/googlefonts/onest) is bundled in WOFF2 format under the [SIL Open Font License](font/OFL.txt). The font license applies to the font only.

The two pages include SoftwareApplication metadata generated from the verified release.
Pages creates a public IndexNow verification file in the project directory on each deployment.
For a manual notice use the current proof and its full URL as `keyLocation`, and submit only
changed pages under `/LumaPair/`. The workflow does not submit URLs or create search accounts.

## Проверка сайта

Запускайте команды выше из корня репозитория. Сборка создаёт английскую и русскую страницы, проверяет метаданные файлов последнего стабильного релиза и берёт снимки из `docs/images`.

Для версии 1.6 сборщик показывает прежние инструкции. Новые тексты для обоих языков находятся в `release-2.mjs` и `guides-2.mjs`. Сохраняйте адреса шести инструкций. Для публикации берите только свежий ответ GitHub о последнем стабильном релизе. В выпуске 2.0.0 у EXE и MSI нет цифровой подписи. Об этом написано рядом с кнопками скачивания. Сверка SHA-256 проверяет целостность файла относительно выпуска. Личность издателя так проверить нельзя.

При изменениях сайта в main и запросах на слияние запускается проверка. Для публикации отдельно запустите Pages на main после независимой сверки четырёх скачанных файлов с утверждёнными копиями. Укажите тег `v2.0.0`, полный SHA коммита тега и SHA-256 каждого файла. В поле `manifest` нужен хеш самого `SHA256SUMS.txt`. Дождитесь сборки, публикации и проверки файлов на домене сайта. Сверьте обе локализации и ссылки. Перед следующим выпуском пересмотрите сообщения о подписи, версию в `approved-release.mjs` и тесты.

`test-versions.mjs` проверяет оба варианта на временных данных. Никогда не загружайте тестовые файлы на сайт. Перед публикацией проверьте на узком экране обе языковые версии, навигацию с клавиатуры, сохранение и отмену в демо. Замените снимки прежнего интерфейса после согласования новых.
