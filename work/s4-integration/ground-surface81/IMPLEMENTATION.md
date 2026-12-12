# Ground81: текущая реализация

10.12.2026. Runtime/game acceptance pending. Candidate80 дал реальные неудачные кадры. Candidate81 использует тот же мир и протокол205; сохранения не очищаются.

Helper `S4UnifiedGroundRepair81.cs` создал четыре новые visual scenes из оригинальных source scenes. В них выключены строго131 ground MeshRenderer по fileID; остальные существующие сериализованные блоки сохранены. Добавлены4 visual meshes, один материал и новый shader с общим repeat sampler. Runtime и full manifest меняют ровно4 visual пути в2049 build scenes. Main меняет только OriginalManifest/ExpectedManifestSha256. Коллайдеры/Nav/authorS3 неизменны.

Фиксация: BINDINGS-r2.json; binary SHA abce85e4c94f7ed302401665fbf412d825f95ba5fcbe0bcc5aadf3c6e7c896d1; source map SHA b272b4275d70de776c1ed06b4f14a245f5a497617d8c185fbf8816cd0067d02a. Float footprint raw missing7.22099e-5м², outside0, после измерительного допуска0.1mm missing0/outside0; координаты не сдвигались.

Actual Editor6000.3.27f1 r6:799737 vertices/68source meshes, max plane height error1.5834e-7м, projected distance2.1315e-6м.2144actual PhysX raypairs, maximum delta1.1921e-7м,4 outside negative controls. PREFLIGHT SHA c08f43547646796ba59a3b69a22f4b3ee2b99671a66aa3554eabf3c6b564efcf. Apply+ValidateForBuild exit0, RECEIPT SHA2b733a084d9fbdf99e0881273ff6240a9f4f0e5a1d1d806ed7e6628ebc6729bf.

История неисправных измерений сохранена: shader r1 превысил D3D sampler16; исправлен общим сэмплером без удаления PBR слоёв. r2–r4 не находили временные meshcolliders; r5 доказал уничтожение transient mesh при смене source scenes. r6 создаёт временные меши после открытия/закрытия источников, владеет их lifetime и уничтожает при cleanup. Порог высоты/покрытия не ослаблялся.

Main53ab5a9fe099a164a9d5888c4e600f0fab86cbfda9b6209c2a20aab48ff8cde3; runtimee6e1573923554cc1425b73ae773073d15122a7e4cc8f1578f6d05ec51ee3cd49; fulld6c8facbcaa11cd27e1e4782e9cc08ea4a87643539653f73171e5e3a02be650f. AuthorS3f2e2aea7… exact.

READINESS81 aac58e60d69bac79a6572c2dc8d3ec4a642f9433d9307db752eeaafc77b01e8d;26432sourcepins SHA18907b0d1e72d1b9205dd29285de84ee97eeb48a531f707b1af55027f406f755. ARM64 exit0/276.36sec/sources unchanged. Нативныйboot/клиенты/QA24 и повторные кадры ещё выполняются. С5пакеты не активированы; integration82 готовит21file согласованно, migration-readers — отдельный необходимый read-only audit/backup7.
