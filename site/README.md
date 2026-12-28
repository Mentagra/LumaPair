# LumaPair on GitHub Pages

Run from the repository root using Node.js 22 or later and the GitHub CLI. No npm dependencies. Choose a clean output directory.

```sh
gh api repos/Mentagra/LumaPair/releases/latest > release.json
node site/build.mjs release.json _site
node site/test.mjs release.json _site
```

Only the files selected by the builder go into the Pages artifact. The default page is English. A Russian browser opens `ru/` unless a visitor has chosen English. No analytics scripts run on the site.

The five topics in `guides.mjs` are published at `guides/<slug>/` and `ru/guides/<slug>/`. Keep slugs stable when editing a guide. The builder adds both versions to the sitemap, the home pages and the related guides. Running `test.mjs` also tests guide links, screenshots, metadata and language selection.

The Pages workflow checks pull requests and deploys from main when the site changes. After a manual Windows release build, Pages reads the current stable release from GitHub. To refresh the site manually, run Pages on main. Never put credentials or local test data in the output directory.

[Onest](https://github.com/googlefonts/onest) is bundled in WOFF2 format under the [SIL Open Font License](font/OFL.txt). The font license applies to the font only.

The two pages include SoftwareApplication metadata generated from the verified release.
Pages creates a public IndexNow verification file in the project directory on each deployment.
For a manual notice use the current proof and its full URL as `keyLocation`, and submit only
changed pages under `/LumaPair/`. The workflow does not submit URLs or create search accounts.

## Проверка сайта

Запускайте команды выше из корня репозитория. Сборка создаёт английскую и русскую страницы, проверяет файлы последнего стабильного релиза и берёт снимки из `docs/images`. Для повторной публикации без выпуска приложения запустите Pages из ветки main.

Тексты пяти инструкций на обоих языках находятся в `guides.mjs`. Сохраняйте существующие адреса при редактировании. Сборка добавляет ссылки на главные страницы и в карту сайта. Тесты проверяют обе версии каждой инструкции, снимки экрана, метаданные и выбор языка.
