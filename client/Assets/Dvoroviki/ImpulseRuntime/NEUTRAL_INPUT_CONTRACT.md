# Импульс: вход для нейтрального G3 preview

Утверждённые body master и причёска `hair_tripo_v004/iteration07` остаются у
художественного владельца. В этом Unity-пакете получена только frozen raw
FBX/float32 transport candidate `82882b28`, не доказанный stock Unity импорт
или вид. До успешной привязки production prefab и Editor capture
`HeadquartersB0View` сохраняет `TemporaryImpulseSilhouette` как fallback.

После selective frozen art handoff координатор должен передать точные пути,
размеры и SHA-256 **каждого** public neutral FBX/texture/material/manifest input.
Только эти проверенные байты материализуются под
`Assets/Dvoroviki/ImpulseRuntime/Art/` (никогда под глобальным `Resources`).
`ImpulseNeutralImportRequest` содержит путь FBX, свежий путь `.asset`, SHA-256
всех используемых файлов, пути body/hair roots внутри импортированного prefab и
направление нейтральной фронтальной камеры. `ImportVerified` сначала проверяет
все bytes/pins и структуру статического prefab, затем создаёт новую binding
asset без overwrite; сохранённую HQ scene оно не меняет. Привязка binding к
сериализованному slot `HeadquartersB0View` и сохранение сцены требуют отдельного
Editor-допуска и повторного readback её GUID/byte pins.

Экспорт для этого узкого preview — evaluated **static** body+hair с authored
normals, UV и сохранёнными материалами. Body root может быть корнем prefab (`.`),
а уникальный HairAttachment — вложенным subtree; hair классифицируется до
body, без изменения исходных transform. Оба содержат хотя бы один
`MeshFilter`+`MeshRenderer` с непустыми индексами и material slots; все
mesh renderers принадлежат одному из них. В production prefab нет компонентов
поведения, Animator, SkinnedMeshRenderer, embedded camera/light или других
скрытых исполнителей. Материалы/маски должны сохранять независимые chestnut и
cyan зоны, но точное соответствие утверждённой внешности проверяется только
позднейшим Unity capture/pixel review, не этим структурным контрактом.

Runtime bridge создаёт только свою сценическую копию static prefab, Camera,
Light и RenderTexture; выводит её через RawImage в **том же**
`HeadquartersG3Layout.Silhouette` rect. Вся созданная им память/объекты
освобождаются при скрытии, смене binding и teardown; imported shared materials
не мутируются и material instances не создаются. Отсутствующий/невалидный
binding или отсутствие героя оставляют прежний fallback/empty state.

FBX сам по себе не переносит исходные FCurves, dynamic normal law, Preserve
Volume DQ и будущую физику волос. Static bake не является их LBS-заменой.
Hair 1.43 млн tris и body 140681 tris пока не имеют mobile budget/LOD PASS;
никакой decimation в этом блоке нет. Сначала проверяются реальные frozen pins,
потом отдельно разрешённый Editor preview/capture; физический Android, FPS,
memory и полная анимация остаются NOT_RUN.
