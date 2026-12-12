# SCAN-UNITY-001 — коррекция smoothness r2

Исходный frozen scan package34 не менялся. Старый packed import с AlphaSource.None потерял A97: фактический RGB24 readback A1. Исправленная копия тех же PNG bytes импортирована FromInput / alphaIsTransparency=false / linear / Uncompressed RGBA32. _SmoothnessTextureChannel0, _GlossMapScale1; декодированная A97/255=.380392. _Color/normal/свет/камера не менялись. Scene назначает ScanReference_Skin_SmoothnessR2.mat; Diagnostic_Scalar97over255.mat используется только для контроля и в scene не назначен. PNG fixed/scalar97/255 совпали по RGB.

Исходный normal OpenGL+Y, без grayscale/green flip, неизменён. Никаких правок albedo/геометрии/roughness-карты для художественной полировки. Source CC BY3.0 Lee Perry-Smith, полная атрибуция/лицензия сохраняются в корне ScanReferenceV1. Подробности и manifests — work/visual-slice-unity/scan-reference-v2/HANDOFF.md.
