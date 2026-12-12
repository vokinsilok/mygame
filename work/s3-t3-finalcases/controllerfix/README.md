# Addressed Python-only controller import

Root actual старт отказал `NameError: hashlib` внутри auction_race_plan до locks/services/HTTP/native. Typed before58 и PG не менялись. Исправление ровно `import hashlib` в staged controller; Unity rebuild не нужен, все956 Linux13/311Mac25/76launcher файлов должны сохраниться.

Preimage controller `6ee6ccdb29e9029697348b95a4ed7af9f922226b261a21a03ac5159575069735` → after `e1842fac5c35bab34439642e16c885adedc6d6b6137fa74ad0cfa37b76508b8b`. Root применяет только этот Python после review/preimage guard. Original trace packet остаётся frozen.

Для actual native использовать **finalcases-controllerfix.py** с прежними args/UUID/маршрутами/лимитами/output runs. Единственное отличие sibling — чтение `manifest-controllerfix.json`; он закрепляет новый active controller SHA и сохраняет старые input pins плюс новый script. Старый finalcases.py честно откажет на изменившемся active controller pin.

AST и pure file-only plan validator с sealed namespace/population прошли; config/passwords/credentials/PG/services не читались/не запускались этим исполнителем. Launcher prep controller pin потребуется отдельной reviewed revision; signed Mac25 QA4 artifact не меняется.
