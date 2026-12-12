#!/usr/bin/env python3
"""Build the approved yard's offline PBR derivatives; writes only detail-v4.

Requires Pillow. No downloads, random textures, sharpening or upscaling.
Photographic detail stays at native 2048². Macro is authored in world metres.
"""
from __future__ import annotations

import hashlib
import json
import math
import shutil
from pathlib import Path

from PIL import Image, ImageStat

ROOT = Path(__file__).resolve().parents[5]
OUT = Path(__file__).resolve().parents[1]
ENV = ROOT / "assets-source/art-sample/realism-yard-v1/environment"
PLASTER = ROOT / "assets-source/visual-slice/environment/realism-v1"
PLASTER_PNG = ROOT / "assets-source/visual-slice/environment/realism-v1-r5/textures"
TEXTURES = OUT / "textures"


def sha(path: Path) -> str:
    return hashlib.sha256(path.read_bytes()).hexdigest()


def rel(path: Path) -> str:
    return path.relative_to(ROOT).as_posix()


def record(path: Path, **extra) -> dict:
    return {"file": rel(path), "bytes": path.stat().st_size,
            "sha256": sha(path), **extra}


def write_json(path: Path, value):
    path.write_text(json.dumps(value, ensure_ascii=False, indent=2) + "\n")


def copy(source: Path, destination: Path):
    destination.parent.mkdir(parents=True, exist_ok=True)
    shutil.copyfile(source, destination)


def ms_map(roughness: Path, destination: Path):
    rough = Image.open(roughness).convert("L")
    zero = Image.new("L", rough.size, 0)
    Image.merge("RGBA", (zero, zero, zero,
                        rough.point(lambda v: 255 - v))).save(destination)


def photographic_maps(asset_id: str, prefix: str, source: Path,
                       normal_override: Path | None = None) -> dict:
    # Albedo remains the exact photograph, copied losslessly into PNG.
    kinds = {"BaseColor": ("diff", "jpg"), "Normal": ("nor_gl", "png"),
             "Roughness": ("rough", "jpg"), "AO": ("ao", "jpg")}
    result = {}
    for channel, (suffix, ext) in kinds.items():
        original = source / f"{asset_id}_{suffix}_2k.{ext}"
        dest = TEXTURES / f"{prefix}_{channel}.png"
        if channel == "Normal":
            copy(normal_override or original, dest)
        elif channel == "AO":
            scalar = Image.open(original).convert("L")
            Image.merge("RGB", (scalar, scalar, scalar)).save(dest)
        else:
            Image.open(original).convert("RGB" if channel == "BaseColor" else "L").save(dest)
        result[channel] = rel(dest)
    packed = TEXTURES / f"{prefix}_MetallicSmoothness.png"
    ms_map(ROOT / result["Roughness"], packed)
    result["MetallicSmoothness"] = rel(packed)
    return result


def gray_compacted_gravel() -> tuple[dict, dict]:
    """Conservative albedo recolour; physical grain detail and scale stay real."""
    src = ENV / "vendor/gravel_floor"
    photo = Image.open(src / "gravel_floor_diff_2k.jpg").convert("RGB")
    # Neutral, lower-contrast damp gravel: preserve photographic variation,
    # suppress the warm bright aggregate that read as a speckled carpet.
    luminance = photo.convert("L", (0.2126, 0.7152, 0.0722, 0))
    source_mean = ImageStat.Stat(luminance).mean[0]
    target_mean = 98.0  # sRGB ~0.384, linear reflectance ~0.122.
    # 8% surviving source chroma avoids an artificial exact gray surface.
    source_chroma = Image.blend(Image.merge("RGB", (luminance,)*3), photo, 0.08)
    channels = []
    for original, tint in zip(source_chroma.split(), (1.018, 1.0, 0.972)):
        recoloured = original.point(lambda v, t=tint: round(max(0, min(255,
                                  (target_mean+(v-source_mean)*0.58)*t))))
        channels.append(recoloured)
    albedo = Image.merge("RGB", tuple(channels))
    path = TEXTURES / "Ground_CompactedGrayGravel_BaseColor.png"
    albedo.save(path)
    maps = {"BaseColor": rel(path)}
    for kind, suffix in (("Normal", "nor_gl"), ("AO", "ao")):
        original = src / f"gravel_floor_{suffix}_2k.{'png' if kind == 'Normal' else 'jpg'}"
        dest = TEXTURES / f"Ground_CompactedGrayGravel_{kind}.png"
        if kind == "Normal":
            copy(original, dest)
        else:
            scalar = Image.open(original).convert("L")
            Image.merge("RGB", (scalar, scalar, scalar)).save(dest)
        maps[kind] = rel(dest)
    rough_source = Image.open(src / "gravel_floor_rough_2k.jpg").convert("L")
    # Broad matte dry response with small measured variations; macro mask
    # adds smooth wet patches independently in the ground shader.
    mean_r = ImageStat.Stat(rough_source).mean[0]
    rough = rough_source.point(lambda v: round(max(185, min(245,
                                      219.0+(v-mean_r)*0.32))))
    path = TEXTURES / "Ground_CompactedGrayGravel_Roughness.png"
    rough.save(path)
    maps["Roughness"] = rel(path)
    path = TEXTURES / "Ground_CompactedGrayGravel_MetallicSmoothness.png"
    ms_map(ROOT / maps["Roughness"], path)
    maps["MetallicSmoothness"] = rel(path)
    return maps, {"sourceMeanSRGB8": source_mean, "targetMeanSRGB8": target_mean,
                  "contrast": 0.58, "sourceChromaFraction": 0.08,
                  "normalStrength": 0.46, "tileMeters": 2.25,
                  "source": "Poly Haven gravel_floor; original grain geometry retained"}


def encode_srgb(value: float) -> int:
    value = max(0, min(1, value))
    return round(255 * (12.92 * value if value <= 0.0031308
                       else 1.055 * value ** (1 / 2.4) - 0.055))


def decode_srgb(value: int) -> float:
    value /= 255
    return value/12.92 if value <= 0.04045 else ((value+0.055)/1.055)**2.4


def macro_maps() -> dict:
    n = 512
    color = Image.new("RGB", (n,n))
    mask = Image.new("RGBA", (n,n))
    pixels, masks = [], []
    # Every broad patch is authored, not a random high-frequency noise field.
    # A 32m square covers the existing hero-yard atlas [-16,+16] X/Z.
    patches = [(-8.0,-5.5,3.4,2.0,-0.10), (-5.3,-11.0,2.9,2.0,-0.12),
               (2.4,-9.0,2.6,1.7,-0.22), (9.1,-7.0,2.1,3.3,-0.12),
               (-9.5,7.5,3.4,2.4,0.08), (4.0,8.0,3.0,2.6,0.07),
               (11.8,6.0,2.4,3.0,-0.06)]
    puddles = [(-6.2,-10.2,2.1,1.25,0.56), (2.7,-9.6,2.0,1.2,0.78),
               (11.2,-3.3,1.6,2.0,0.48)]
    def blob(x,z,cx,cz,sx,sz):
        return math.exp(-0.5*((x-cx)/sx)**2 - 0.5*((z-cz)/sz)**2)
    for py in range(n):
        # PNG row 0 is +Z; Unity bottom UV 0 therefore remains -Z.
        z = 16 - (py+0.5) * 32/n
        for px in range(n):
            x = -16 + (px+0.5) * 32/n
            variation = 1.035 + 0.025*math.sin(x*math.tau/12)*math.cos(z*math.tau/15)
            for cx,cz,sx,sz,a in patches:
                variation += a*blob(x,z,cx,cz,sx,sz)
            # Paired shallow approach ruts: 9m long, 0.55m broad, curved
            # gently into the door route. They affect color/wetness only.
            route = math.exp(-0.5*((z+10.7)/3.8)**6)
            centre = 7.9 + 0.14*(z+10.7)
            rut = max(math.exp(-0.5*((x-(centre+offset))/0.28)**2)
                      for offset in (-0.78, 0.78))*route
            wet = max([0.035, rut*0.47] +
                      [a*blob(x,z,cx,cz,sx,sz) for cx,cz,sx,sz,a in puddles])
            variation -= 0.07*rut
            # Neutral earth hue, <=3% chroma: no orange/green camouflage.
            base = 0.205 * max(0.62, min(1.18, variation))
            rgb = tuple(encode_srgb(base*t) for t in (1.018,1.0,0.977))
            pixels.append(rgb)
            masks.append((0,0,0,round(255*min(0.82,wet))))
    color.putdata(pixels)
    mask.putdata(masks)
    cp = TEXTURES / "Yard_MacroColor_512.png"
    mp = TEXTURES / "Yard_MacroWetness_512.png"
    color.save(cp)
    mask.save(mp)
    mean_rgb = [sum(decode_srgb(p[c]) for p in pixels)/(n*n) for c in range(3)]
    mean_scalar = sum(mean_rgb)/3
    return {"macroTexture": rel(cp), "macroMaskTexture": rel(mp),
            "dimensions": [n,n], "worldBoundsXZ_m": [-16,-16,16,16],
            "pixelMeters": 32/n, "macroMeanLinearRGB": mean_rgb,
            "macroMeanLinearScalar": mean_scalar,
            "macroEncoding": "sRGB color; shader divides linear sampled RGB by spatial mean",
            "wetnessEncoding": "Linear RGBA; R=G=B=0, A=wetness; opaque color has no wetness alpha",
            "routes": "paired shallow 9m approach ruts and three authored 3–6m damp patches; no geometry displacement"}


def material(name: str, maps: dict, tile: float, *, base=None,
             normal: float=0.6, roughness: float=0.85) -> dict:
    return {"materialName": name, "maps": maps, "baseColor": base or [1,1,1,1],
            "metallic": 0, "roughness": roughness, "normalStrength": normal,
            "textureScale": [2/tile,2/tile],
            "srgb": {key: key=="BaseColor" for key in maps},
            "normalConvention": "OpenGL +Y", "metallicChannel": "R",
            "smoothnessChannel": "A"}


def main():
    TEXTURES.mkdir(parents=True, exist_ok=True)
    acquisition = json.loads((OUT / "vendor/ACQUISITION.json").read_text())
    provenance = []
    for asset in acquisition:
        for details in asset["maps"].values():
            file = OUT / details["file"]
            assert file.stat().st_size == details["bytes"] and sha(file) == details["sha256"], file
        provenance.append({**asset, "maps": {k: {**v, "file": rel(OUT / v["file"])}
                                            for k,v in asset["maps"].items()}})
    worn_record = next(r for r in json.loads((PLASTER / "vendor/resource-provenance.json").read_text())["resources"]
                       if r["id"] == "worn_plaster_wall")
    used_worn = {k:v for k,v in worn_record["maps"].items() if k != "Displacement"}
    worn_vendor = OUT / "vendor/worn_plaster_wall"
    for d in used_worn.values():
        original = PLASTER / d["file"]
        assert sha(original) == d["sha256"], original
        copy(original, worn_vendor / original.name)
    for filename in ("metadata.json", "files.json"):
        copy(PLASTER / "vendor/worn_plaster_wall" / filename, worn_vendor / filename)
    provenance.append({**worn_record,
                       "maps": {k: {**v, "file": rel(OUT / v["file"])} for k,v in used_worn.items()},
                       "metadata_snapshot": rel(worn_vendor / "metadata.json"),
                       "localVendor": rel(worn_vendor),
                       "normalConversion": record(PLASTER_PNG / "worn_plaster_wall_Normal.png",
                                                  note="Existing 2048² OpenGL PNG conversion from the above EXR; copied without editing")})
    ground_record = next(r for r in json.loads((ENV / "PROVENANCE.json").read_text())["newPhotoSources"]
                         if r["id"] == "gravel_floor")
    for d in ground_record["maps"]:
        assert sha(ROOT / d["file"]) == d["sha256"], d["file"]
    provenance.append(ground_record)
    licenses = OUT / "vendor/licenses"
    for name in ("PolyHaven-license-2026-10-22.html", "CC0-1.0-legalcode-2026-10-22.html"):
        copy(PLASTER / "vendor/licenses" / name, licenses / name)
    copy(ENV / "vendor/PolyHaven-license-2026-10-30.html", licenses / "PolyHaven-license-2026-10-30.html")

    plaster = photographic_maps("worn_plaster_wall", "Wall_WornPlaster", worn_vendor,
                                PLASTER_PNG / "worn_plaster_wall_Normal.png")
    brick = photographic_maps("red_brick", "Wall_RedBrick", OUT / "vendor/red_brick")
    concrete = photographic_maps("rough_concrete", "Concrete_Rough", OUT / "vendor/rough_concrete")
    ground, ground_method = gray_compacted_gravel()
    macro = macro_maps()
    materials = [material("Building_WeatheredPlaster", plaster, 1.8, normal=0.58),
                 material("Building_ExposedBrick", brick, 1.4, normal=0.68),
                 material("Building_Concrete", concrete, 1.23, base=[0.80,0.81,0.79,1], normal=0.5),
                 material("Concrete_Plinth", concrete, 1.23, base=[0.66,0.68,0.65,1], normal=0.5)]
    gm = material("Yard_GravelWet", ground, 2.25, normal=0.46, roughness=0.86)
    gm.update({"tileMeters": 2.25, "macroTexture": macro["macroTexture"],
               "macroMaskTexture": macro["macroMaskTexture"]})
    # Ground detail is sampled in metres by its shader; textureScale is for
    # the ordinary 2m mesh UV fallback and must not be applied twice there.
    materials.append(gm)
    write_json(OUT / "MATERIAL_OVERRIDES.json", {"materials": materials})
    write_json(OUT / "PROVENANCE.json", {"date": "2026-10-30", "pathBase": "repo-root", "credit": "Powered by Poly Haven — https://polyhaven.com",
                "scope": "offline CC0 photo-PBR adaptation and DevGame authored scalar macro data; no purchases or extracted game assets",
                "resources": provenance,
                "licenses": [record(p) for p in sorted(licenses.iterdir())],
                "derivedGround": ground_method, "authoredMacro": macro})
    # This is the single necessary channels/size control. No Unity test or
    # game acceptance can be inferred from data-file validation.
    checks = []
    for p in sorted(TEXTURES.glob("*.png")):
        im = Image.open(p)
        assert im.size == ((512,512) if "Macro" in p.name else (2048,2048)), p
        bands = im.getbands()
        extrema = im.getextrema()
        if "MetallicSmoothness" in p.name:
            assert im.mode == "RGBA" and extrema[:3] == ((0,0),)*3, p
            rough = Image.open(p.with_name(p.name.replace("MetallicSmoothness", "Roughness"))).convert("L")
            assert im.getchannel("A").tobytes() == rough.point(lambda v: 255-v).tobytes(), p
        ranges = [extrema] if len(bands) == 1 else extrema
        checks.append(record(p, size=list(im.size), mode=im.mode,
                             pngSampleBitDepth=p.read_bytes()[24],
                             rangesUnit="Pillow decoded uint8; original normal PNG bytes preserved",
                             channelRanges=dict(zip(bands,ranges)),
                             meanSRGB8=ImageStat.Stat(im).mean))
    write_json(OUT / "MAP_CHANNELS.json", {"status": "source-data control passed; Unity/import/game not run",
                "allPhotoMapsNative2048": True, "allDielectricMS_R0_A1minusRoughness": True,
                "macro": macro, "textures": checks,
                "sourceGenerator": record(Path(__file__))})
    print(f"Prepared {len(materials)} materials, {len(checks)} PNG maps; channel/dimension control PASS")
    print(f"Macro mean linear RGB {macro['macroMeanLinearRGB']}; scalar {macro['macroMeanLinearScalar']:.9f}")


if __name__ == "__main__":
    main()
