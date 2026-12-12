# QA10 final head — SOURCE-ONLY release и штатная установка

Ничего не подписано/опубликовано/установлено этим пакетом. Ключ/credentials не читались. Existing QA9/QA4..8/normal S2seq29/trust/data не изменены. Root исполняет после actual artGO и review: pending остаётся неизменным, для каждой разрешённой фазы отдельный explicit binding sibling с SHA. Все readiness/artGO flags сейчас false; runtime=null, package-summary ref=null. Candidate36 source587f235…/FROZEN7fdda5…/witnessd0b4… сохранён только как historical superseded compile reference: actual side-fit НЕartGO. Исполняемые candidate/source/witness/counts refs снова null; будущий37 Root свяжет только по actual freeze/artGO, без automatic latest/fallback.

Один внешний qa10-release.py, без нового installer. Только local TEST_ONLY release s3.0.0-dev-qa-macos-r10/sequence10; sharedselected9→10 штатно монотонно разрешён. Старый selected4 не считается текущим. Existing RSA3072/keyID/publicSHA671177… используется readonly; private key читается только будущей prepare после explicit flags и всех source/preservation guards, не выводится и не копируется. Shared trust не меняется; новый отдельный public trust min10.

Root-only фазы (здесь НЕ выполнялись):
```sh
/private/tmp/devgame-s3-release-py312/bin/python work/s3-t3-launcher/qa10-head-final-staged/qa10-release.py \
  --phase prepare --execute-reviewed --binding ROOT_REVIEWED_BINDING --binding-sha256 EXACT_SHA
```
Prepare повторяет release_delivery.package_variant/sign/verify_manifest(min9 и10)/verify_artifact и package-s1.verify_s3_build. Проверяет fullcurrent source587/3compilewitness/universal2/genuine marker; полный TAR312 с настоящими SHA/modes, без preview/syntheticmarker.360s/nice10. Только новый prepared/{release,config,payload,package-summary}; fresh-launcher-data НЕ создаётся. На partial/timeout не retry/resign/reset: сохраняется одноразовый output.

Root review actual package-summary → новый binding.package_summary path/SHA +phase_ready.promote, затем та же команда с --phase promote.180s, безHTTP. Создаются только immutable localQA release10 из двух exact файлов и shared selected9→10. RAW selected9 сохраняется CreateNew/O_NOFOLLOW/0600 ДО копирования; incoming→dest только при ABSENT; послеrename разрешён только собственный inode/realowned0700/exact2files600+SHA. SHA tempfile проверяется непосредственно ПЕРЕД os.replace и SHAselected10 сразу после. Sharedtrust/QA4..9/normal29/installwitness остаются exact. Старые две now-existing QA9 absences не наследуются: QA9release+installedroot защищаются положительными exact guards; прочие старые absence witnesses остаются strict.

## Штатный install БЕЗ login/аккаунта

В готовом S3Bootstrap30 launcher кнопка «Установить / проверить / восстановить» доступна без login: S1Window:27,49–53 не проверяет platform.Access; S1ReleaseInstaller использует отдельный HttpClient→public /s1/v1/releases/current→production InstallStore.InstallAsync. CLI install у Program.Main нет (всегда desktop). Поэтому собственный installer/helper не пишется.

После публикации Root предоставляет свой loopback common5280 с actual current release10; world/native не нужны. Закрыть старый launcher/child. Открыть прежний apps/launcher/Builds/S3Bootstrap30/DevGameLauncher.app с ТОЛЬКО новыми публичными настройками prepared/config/launcher-environment.json: common5280, trust prepared/config/dev-trust.json, dataRoot **work/s3-t3-launcher/qa10-head-final-staged/fresh-launcher-data**, DOTNET_ROOT прежний. Без Synthetic/Development/probe/bypass/PTT/Vox env. Existing QA9 loggedout/dataRoot не использовать и не менять.

Сразу нажать Install; не Login/Register/«Запустить игру». Дождаться «Подписанный S3 клиент установлен и проверен», закрыть launcher. Ни credentials, ни ручной Continue/каталог/admission/Metal/wholeGUI не повторяются. Свежий QA10 root нужен для отдельного state/sequencefloor10 и сохранения installedQA9; существующий GUI5c24 carry — протокол/обычная доставка/bridge, а не автоматический artPASS новой игры.

После UI install Root разрешает phase_ready.verify-installed в новом binding, та же команда с --phase verify-installed. Это readonly filesystem proof (180s): committed/state/ready EXACT6 fields, release10/payload/artifact/manifest, initialized1/noPending, штатный version ID; установленный signed manifest и full tree **311app+genuine marker**, SHA/size-compatible inventory/modes/noSym/executable и current candidate source до/после. Output installed-proof.json CreateNew; child НЕ запускается. Source art/native после нового candidate доказывается отдельным actual Root показом, не этой установкой.

Один скрипт не вызывает HTTP/API/SQL/Docker/Unity/apps/signingCLI и не стартует сервисы; crypto/package primitives запускает только будущий Root prepare. Публикация только explicit Root localQA10; никаких normalS2/prod/external releases. Windows runtime исключён. Здесь только AST/hash/source inspection, без CLI/help/imports проекта/tests/crypto/install.
