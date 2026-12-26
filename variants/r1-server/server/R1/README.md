# Дворовики R1 server

Runnable .NET10/PostgreSQL modular monolith; только INTERNAL/SYNTHETIC loopback fixture, не production-приёмка. Stack pinned: SDK10.0.401, Npgsql10.0.3, существующий PG17.2. Legacy server/domain/client/data не редактируются.

Canonical entry: `Contracts/current.json` →самодостаточный `Contracts/contract-v1.3-e02.json`, SHA256 проверяется при загрузке. Wire-envelope1.3.0 сохранён; E02revision добавляет14typedHTTProutes, итого68/158defs/0unresolvedrefs. Все frozen predecessors/историческиеfailed checkpoints сохранены. `Contracts/proposals/**` —active=false.

Модули: `Engine.Auth` —P256 challenge/session/recovery/профильные права; `Engine.Progress/Activity` —серверные билеты/измерения/domain/receipt/outbox; `Engine.Matches` —Chalk/Varezhka/private projections; `Engine.Social` —шесть scope/частная семья/блок/жалоба; `Engine.Purchases` —verify/restore/refund provider seam без XP/силы. `Store` —short row-lock transaction+JSONB state/уникальные ledger mirrors, `DeletionFences` —защита fresh restore старого snapshot.

Pure domain ProjectReferences read-only: ChalkDuel/Progression/Headquarters, tree `f0a2e4ecff8f4c11cfc955a341d89895353ee5c8`. `Inputs/Content-039d2771` —весь frozen авторский каталог; loader сверяет manifest hashes. Два exact MVP codec/provider source под `Inputs/Mvp-1c0051eb` компилируются с прежними типами. ReceiptReference и раннийContent-adfed002 сохраняют provenance, но не компилируются/не выдаются как актуальный каталог.

Актуальные E02consumer/команды/backup/stop: E02 инструкция. Экспедиции/находки/inventory/gear/декор —`Expeditions/**`, snapshot adapter039d сcanonicalhash. E02bundle —`builds/DV-R1-SERVER/E02/publish01`; полныежурналы —`reports/DV-R1-SERVER/E02`. Source-only `--e02-only`/`--e02-contract`; default включает старые+E01+E02sourcechecks безlistener/PG. Старые978/43+7+43переиспользованы, не новое E02исполнение. E01и прочие старые инструкции/архивы —история, не runtimeдопуск.

Публичные пользователи/age/consent/channel/payment provider/real school verification закрыты. E01 включает принятые30XP/квоты/L4L6+7дней/4зачёта×6scopes и production Automatics shield2. Старый policy-null источник не переоценивается, default legacy fixture policy остаётся gated. Stage1 —не4готовые внешности; art/client/phone/pilot остаются отдельным владельцам и приёмкам. Nearby manual guests2–6 дают ровно0progress; игровой сценарий на устройстве этим API не доказан.
