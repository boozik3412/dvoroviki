# Дворовики R1 server

Runnable .NET10/PostgreSQL modular monolith; только INTERNAL/SYNTHETIC loopback fixture, не production-приёмка. Stack pinned: SDK10.0.401, Npgsql10.0.3, существующий PG17.2. Legacy server/domain/client/data не редактируются.

Canonical entry: `Contracts/current.json` →самодостаточный `Contracts/contract-v1.2.json`, SHA256 проверяется при загрузке; frozen v1/v1.1 и ранние дополнения сохранены. CF01/02/03 — `Contracts/CF-RESOLUTION.md`, полный CF04 — `Contracts/CF04-RESOLUTION.md`. `Contracts/proposals/**` —active=false, сервер не загружает и не исполняет.

Модули: `Engine.Auth` —P256 challenge/session/recovery/профильные права; `Engine.Progress/Activity` —серверные билеты/измерения/domain/receipt/outbox; `Engine.Matches` —Chalk/Varezhka/private projections; `Engine.Social` —шесть scope/частная семья/блок/жалоба; `Engine.Purchases` —verify/restore/refund provider seam без XP/силы. `Store` —short row-lock transaction+JSONB state/уникальные ledger mirrors, `DeletionFences` —защита fresh restore старого snapshot.

Pure domain ProjectReferences read-only: ChalkDuel/Progression/Headquarters, tree `f0a2e4ecff8f4c11cfc955a341d89895353ee5c8`. `Inputs/Content-039d2771` —весь frozen авторский каталог; loader сверяет manifest hashes. Два exact MVP codec/provider source под `Inputs/Mvp-1c0051eb` компилируются с прежними типами. ReceiptReference и раннийContent-adfed002 сохраняют provenance, но не компилируются/не выдаются как актуальный каталог.

Команды/запуск/backup/stop: эксплуатационная инструкция. Checks: `server/R1.Checks`, по умолчанию без listener/PG. Полные успешные и failed журналы: `reports/DV-R1-SERVER`; текущий bundle —`builds/DV-R1-SERVER/publish03` (v1.2 source/build, не внешний deploy и не byte-exact runtime acceptance). Publish01/02 сохранены как прежние версии.

Публичные пользователи/age/consent/channel/payment provider/real school verification закрыты. Numeric arena rewards, score formula, Automatics и hero unlock thresholds не выдуманы: `pending_policy`/`*_required`. Есть исполнимые fixture-values для проверки механики и неактивные предложения, но они не canon. Stage1 в раннем серверном Hero —не4готовые внешности; models/wardrobe/visual mapping остаются владельцу клиента/арта. Nearby manual guests2–6 дают ровно0progress; полноценный игровой сценарий «Разделённый код» на устройстве этим API не доказан.
