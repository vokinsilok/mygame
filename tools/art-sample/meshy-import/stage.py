#!/usr/bin/env python3
"""Изолированная подготовка реальной поставки Meshy; Unity и raw не изменяются."""
from __future__ import annotations

import argparse
import base64
import hashlib
import io
import json
import math
import re
import shutil
import struct
import sys
import zipfile
from pathlib import Path, PurePosixPath
from urllib.parse import unquote, urlsplit

from PIL import Image

ROOT = Path(__file__).resolve().parents[3]
SOURCES = ROOT / "assets-source/meshy"
STAGING = ROOT / "work/meshy-import/staged"
MAX_FILE = 512 * 1024 * 1024


def digest(path):
    with path.open("rb") as stream:
        return hashlib.file_digest(stream, "sha256").hexdigest()


def write_json(path, value):
    path.parent.mkdir(parents=True, exist_ok=True)
    path.write_text(json.dumps(value, ensure_ascii=False, indent=2) + "\n", encoding="utf-8")


def under(path, root):
    result = path.resolve()
    if not result.is_relative_to(root.resolve()):
        raise ValueError("Путь вне разрешённого каталога: " + str(path))
    return result


def relative(path):
    return str(path.relative_to(ROOT))


def checked_file(path, expected=None):
    if not path.is_file() or path.stat().st_size > MAX_FILE:
        raise ValueError("Нет файла или размер более 512 MiB: " + str(path))
    if expected is not None and (not re.fullmatch(r"[0-9a-f]{64}", expected) or digest(path) != expected):
        raise ValueError("SHA256 не совпадает: " + str(path))
    return path


def source_ref(ref, asset_root):
    return checked_file(under(ROOT / ref["path"], asset_root), ref["sha256"])


def local_uri(uri):
    parsed = urlsplit(uri)
    if parsed.scheme or parsed.netloc or parsed.query or parsed.fragment or "\\" in uri:
        raise ValueError("Допустим только локальный относительный URI; сетевые URI не загружаются")
    decoded = unquote(parsed.path)
    if not decoded or PurePosixPath(decoded).is_absolute():
        raise ValueError("Недопустимый локальный URI")
    return decoded


def inspect_fbx(path):
    data = path.read_bytes()
    binary = data.startswith(b"Kaydara FBX Binary  \x00\x1a\x00")
    refs = set()
    if binary:
        # Скалярные FBX S properties не являются zlib-массивами. Это лишь
        # перечень ссылок, не разбор геометрии/осей и не гарантия полноты.
        for name in (b"RelativeFilenameS", b"FileNameS", b"FilenameS"):
            start = 0
            while (start := data.find(name, start)) >= 0:
                offset = start + len(name)
                if offset + 4 <= len(data):
                    length = struct.unpack_from("<I", data, offset)[0]
                    if 0 < length <= 4096 and offset + 4 + length <= len(data):
                        refs.add(data[offset + 4:offset + 4 + length].decode("utf-8", errors="replace"))
                start = offset
    else:
        refs.update(x.decode("utf-8", errors="replace") for x in re.findall(
            rb'(?:RelativeFilename|FileName|Filename)\s*:\s*"([^"\r\n]+)"', data))
    safe_refs = []
    for ref in sorted(refs):
        normalized = ref.replace("\\", "/")
        absolute = normalized.startswith("/") or bool(re.match(r"^[A-Za-z]:", normalized))
        safe_refs.append({"path": PurePosixPath(normalized).name if absolute else normalized,
                          "absolutePathRedacted": absolute})
    return {"format": "fbx", "binary": binary,
            "fbxVersion": struct.unpack_from("<I", data, 23)[0] if binary and len(data) >= 27 else None,
            "textureReferencesBestEffort": safe_refs, "axesAndGeometryVerified": False}


class Glb:
    def __init__(self, path, boundary, copy_dependency=None):
        self.path, self.boundary, self.copy_dependency = path, boundary, copy_dependency
        raw = path.read_bytes()
        if len(raw) < 20 or struct.unpack_from("<4sII", raw) != (b"glTF", 2, len(raw)):
            raise ValueError("Ожидается полный GLB v2: " + str(path))
        offset, chunks = 12, {}
        while offset < len(raw):
            if offset + 8 > len(raw):
                raise ValueError("Оборван заголовок GLB chunk")
            size, kind = struct.unpack_from("<II", raw, offset)
            offset += 8
            if size % 4 or offset + size > len(raw) or kind in chunks:
                raise ValueError("Повреждён либо повторён GLB chunk")
            chunks[kind] = raw[offset:offset + size]
            offset += size
        self.document = json.loads(chunks[0x4e4f534a].decode("utf-8"))
        if self.document.get("asset", {}).get("version") != "2.0":
            raise ValueError("Поддерживается только glTF 2.0")
        self.binary = chunks.get(0x004e4942, b"")
        self.buffers = {}

    def uri(self, value):
        if value.startswith("data:"):
            header, payload = value.split(",", 1)
            if not header.endswith(";base64"):
                raise ValueError("Поддерживается только base64 data URI")
            return base64.b64decode(payload, validate=True)
        path = checked_file(under(self.path.parent / local_uri(value), self.boundary))
        if self.copy_dependency:
            self.copy_dependency(path)
        return path.read_bytes()

    def buffer(self, index):
        if index not in self.buffers:
            spec = self.document["buffers"][index]
            data = self.uri(spec["uri"]) if "uri" in spec else self.binary if index == 0 else None
            if data is None or len(data) < spec["byteLength"]:
                raise ValueError("Оборван glTF buffer")
            self.buffers[index] = data
        return self.buffers[index]

    def image(self, index):
        spec = self.document["images"][index]
        if "uri" in spec:
            return self.uri(spec["uri"])
        view = self.document["bufferViews"][spec["bufferView"]]
        data = self.buffer(view["buffer"])
        start, length = view.get("byteOffset", 0), view["byteLength"]
        if start < 0 or length < 1 or start + length > len(data):
            raise ValueError("Повреждён image bufferView")
        return data[start:start + length]

    def summary(self):
        doc = self.document
        positions = [doc["accessors"][primitive["attributes"]["POSITION"]]
                     for mesh in doc.get("meshes", []) for primitive in mesh.get("primitives", [])
                     if "POSITION" in primitive.get("attributes", {})]
        return {"format": "glb", "version": "2.0", "materials": len(doc.get("materials", [])),
                "images": len(doc.get("images", [])), "meshes": len(doc.get("meshes", [])),
                "skins": len(doc.get("skins", [])), "animations": len(doc.get("animations", [])),
                "extensionsUsed": doc.get("extensionsUsed", []),
                "localPositionAccessorMetadata": [{key: accessor.get(key) for key in ("count", "min", "max")} for accessor in positions],
                "accessorBoundsRecomputed": False,
                "axesAndGeometryVerified": False}


def unpack(source, target):
    with zipfile.ZipFile(source) as archive:
        entries = archive.infolist()
        if len(entries) > 10000 or sum(x.file_size for x in entries) > 1024 * 1024 * 1024:
            raise ValueError("ZIP превышает 10000 entries или 1 GiB распакованного размера")
        names = set()
        for entry in entries:
            name = PurePosixPath(entry.filename)
            mode = entry.external_attr >> 16
            if (name.is_absolute() or ".." in name.parts or "\\" in entry.filename or
                    re.match(r"^[A-Za-z]:", entry.filename) or mode & 0o170000 == 0o120000 or
                    entry.file_size > MAX_FILE or entry.filename.casefold() in names):
                raise ValueError("Небезопасный или повторённый ZIP member: " + entry.filename)
            names.add(entry.filename.casefold())
        for entry in entries:
            dest = under(target / entry.filename, target)
            if entry.is_dir():
                dest.mkdir(parents=True, exist_ok=True)
            else:
                dest.parent.mkdir(parents=True, exist_ok=True)
                with archive.open(entry) as source_stream, dest.open("xb") as output_stream:
                    shutil.copyfileobj(source_stream, output_stream)


def factor(value, name, maximum=1):
    if not isinstance(value, (int, float)) or not math.isfinite(value) or not 0 <= value <= maximum:
        raise ValueError("Некорректный material factor: " + name)
    return float(value)


def transform_contract(value):
    if not isinstance(value, dict) or not value.get("pivot") or not value.get("evidence"):
        raise ValueError("transform требует явные pivot и evidence; масштаб не угадывается")
    scale = value.get("metersPerSourceUnit")
    if not isinstance(scale, (float, int)) or not math.isfinite(scale) or scale <= 0:
        raise ValueError("Нужен положительный metersPerSourceUnit")
    axes = value.get("sourceAxes", {})
    if (axes.get("up") not in ("+X", "-X", "+Y", "-Y", "+Z", "-Z") or
            axes.get("forward") not in ("+X", "-X", "+Y", "-Y", "+Z", "-Z") or
            axes["up"][-1] == axes["forward"][-1] or axes.get("handedness") not in ("left", "right")):
        raise ValueError("Нужны явные ортогональные sourceAxes up/forward/handedness")
    if value.get("axisConversion") not in ("pending-isolated-verification", "reviewed-export"):
        raise ValueError("Указать axisConversion: pending-isolated-verification или reviewed-export")
    return value


class Stage:
    def __init__(self, manifest, target, asset_root):
        self.manifest, self.target, self.asset_root = manifest, target, asset_root
        self.blockers = []
        self.textures = []
        self.glb = None
        self.image_cache = {}
        self.provenance = []

    def copy(self, source, target):
        before = digest(source)
        target.parent.mkdir(parents=True, exist_ok=True)
        if not target.exists():
            shutil.copyfile(source, target)
        elif digest(source) != digest(target):
            raise ValueError("Конфликт файлов: " + str(target))
        if digest(target) != before or digest(source) != before:
            raise ValueError("Исходник менялся во время копирования: " + str(source))
        self.provenance.append({"source": relative(source), "staged": str(target.relative_to(self.target)),
                                "sha256": before})
        return target

    def texture(self, data, name, role):
        # Исходные байты сохраняются отдельно, включая неиспользуемую альфу.
        original = self.target / "textures/original" / (name + ".bin")
        original.parent.mkdir(parents=True, exist_ok=True)
        original.write_bytes(data)
        with Image.open(io.BytesIO(data)) as image:
            if image.format not in ("PNG", "JPEG", "TGA", "BMP", "TIFF", "WEBP"):
                raise ValueError("Неподдерживаемый формат texture: " + str(image.format))
            if image.mode.startswith("I") or image.mode == "F":
                raise ValueError("16/32-bit texture требует отдельного согласованного преобразования")
            image.load()
            result = image.convert("RGBA")
        self.textures.append({"original": str(original.relative_to(self.target)), "sha256": hashlib.sha256(data).hexdigest(),
                              "role": role, "size": list(result.size)})
        return result

    def map(self, spec, role):
        if not spec:
            return None
        if "imageIndex" in spec:
            key = spec["imageIndex"]
            if key not in self.image_cache:
                self.image_cache[key] = self.texture(self.glb.image(key), "glb-image-" + str(key), "glTF-image")
            return self.image_cache[key].copy()
        if not spec.get("sha256"):
            raise ValueError("Явная FBX-карта требует sha256")
        path = checked_file(under(self.model.parent / spec["path"], self.boundary), spec["sha256"])
        if self.boundary == self.asset_root:
            self.copy(path, self.target / "source" / path.relative_to(self.asset_root))
        return self.texture(path.read_bytes(), role + "-" + digest(path)[:12], role)

    def glb_materials(self):
        doc = self.glb.document
        result = []
        if doc.get("extensionsUsed"):
            self.blockers.append("glTF extensions требуют отдельной проверки: " + ", ".join(doc["extensionsUsed"]))
        if doc.get("skins") or doc.get("animations"):
            self.blockers.append("Поставка содержит skins/animations; статический item не подтверждён")
        materials = list(doc.get("materials", []))
        if not materials or any("material" not in p for m in doc.get("meshes", []) for p in m.get("primitives", [])):
            materials.append({"name": "gltf-default"})
        for index, material in enumerate(materials):
            pbr = material.get("pbrMetallicRoughness", {})
            maps, texture_slots = {}, {}
            for key, spec in (("BaseColor", pbr.get("baseColorTexture")), ("MetallicRoughness", pbr.get("metallicRoughnessTexture")),
                              ("Normal", material.get("normalTexture")), ("AO", material.get("occlusionTexture"))):
                if not spec:
                    continue
                texture = doc["textures"][spec["index"]]
                if "source" not in texture:
                    raise ValueError("Texture без обычного image source: расширение не поддержано")
                maps[key] = {"imageIndex": texture["source"]}
                sampler = doc.get("samplers", [])[texture["sampler"]] if "sampler" in texture else {}
                texture_slots[key] = {"texCoord": spec.get("texCoord", 0), "sampler": sampler,
                                      "extensions": spec.get("extensions", {})}
                if spec.get("texCoord", 0) != 0 or spec.get("extensions"):
                    self.blockers.append(f"Материал {index}/{key}: UV/texture transform требует адаптера")
                if any(sampler.get(axis, 10497) != 10497 for axis in ("wrapS", "wrapT")):
                    self.blockers.append(f"Материал {index}/{key}: sampler требует отдельной настройки Unity")
            if material.get("emissiveTexture") or any(material.get("emissiveFactor", [0, 0, 0])):
                self.blockers.append(f"Материал {index}: emission не перенесена в Standard-карты")
            result.append({"name": material.get("name", "material-" + str(index)), "gltfMaterialIndex": index,
                           "baseColorFactor": pbr.get("baseColorFactor", [1, 1, 1, 1]),
                           "metallicFactor": pbr.get("metallicFactor", 1), "roughnessFactor": pbr.get("roughnessFactor", 1),
                           "normalStrength": material.get("normalTexture", {}).get("scale", 1),
                           "occlusionStrength": material.get("occlusionTexture", {}).get("strength", 1),
                           "alphaMode": material.get("alphaMode", "OPAQUE"), "alphaCutoff": material.get("alphaCutoff", .5),
                           "doubleSided": material.get("doubleSided", False), "maps": maps, "textureSlots": texture_slots,
                           "normalConvention": "glTF/OpenGL+Y", "normalGreenFlip": False})
        return result

    def materials(self, entries):
        output = []
        (self.target / "textures").mkdir(parents=True, exist_ok=True)
        names = [entry["name"] for entry in entries]
        if len(set(names)) != len(names):
            self.blockers.append("Имена материалов повторяются; remap должен использовать glTF index/stagedName")
        for index, material in enumerate(entries):
            name = material["name"]
            prefix = f"m{index:03d}_" + (re.sub(r"[^A-Za-z0-9_-]", "_", name)[:60] or "material")
            maps = material.get("maps", {})
            base = self.map(maps.get("BaseColor"), "BaseColor") or Image.new("RGBA", (1, 1), (255, 255, 255, 255))
            color = material.get("baseColorFactor", [1, 1, 1, 1])
            if len(color) != 4:
                raise ValueError("baseColorFactor должен иметь 4 компонента")
            color = [factor(x, "baseColorFactor") for x in color]
            def color_lut(multiplier):
                values = []
                for byte in range(256):
                    srgb = byte / 255
                    linear = srgb / 12.92 if srgb <= .04045 else ((srgb + .055) / 1.055) ** 2.4
                    scaled = linear * multiplier
                    encoded = scaled * 12.92 if scaled <= .0031308 else 1.055 * scaled ** (1 / 2.4) - .055
                    values.append(round(encoded * 255))
                return values
            base = Image.merge("RGBA", tuple(base.getchannel(c).point(color_lut(v) if c != "A" else [round(x * v) for x in range(256)])
                                             for c, v in zip("RGBA", color)))
            normal = self.map(maps.get("Normal"), "Normal") or Image.new("RGBA", (1, 1), (128, 128, 255, 255))
            packed = self.map(maps.get("ORM") or maps.get("MetallicRoughness"), "MetallicRoughness")
            rough = self.map(maps.get("Roughness"), "Roughness") if packed is None else None
            metal = self.map(maps.get("Metallic"), "Metallic") if packed is None else None
            size = next((x.size for x in (packed, rough, metal) if x is not None), (1, 1))
            if any(x is not None and x.size != size for x in (rough, metal)):
                raise ValueError("Roughness/Metallic имеют разный размер; resize не выполняется автоматически")
            def channel(image, channel_name, multiplier, invert=False):
                value = image.getchannel(channel_name) if image is not None else Image.new("L", size, 255)
                return value.point([round((1 - x / 255 * multiplier if invert else x / 255 * multiplier) * 255) for x in range(256)])
            rough_factor = factor(material.get("roughnessFactor", 1), "roughnessFactor")
            metal_factor = factor(material.get("metallicFactor", 1), "metallicFactor")
            metallic = channel(packed if packed is not None else metal, "B" if packed is not None else maps.get("Metallic", {}).get("channel", "R"), metal_factor)
            smoothness = channel(packed if packed is not None else rough, "G" if packed is not None else maps.get("Roughness", {}).get("channel", "R"), rough_factor, True)
            ms = Image.merge("RGBA", (metallic, Image.new("L", size, 0), Image.new("L", size, 0), smoothness))
            ao = self.map(maps.get("AO"), "AO")
            if ao is None and maps.get("ORM"):
                ao = packed
            ao_channel = ao.getchannel("R") if ao is not None else Image.new("L", (1, 1), 255)
            ao = Image.merge("RGBA", (ao_channel, ao_channel, ao_channel, Image.new("L", ao_channel.size, 255)))
            alpha_mode = {"OPAQUE": "Opaque", "MASK": "Clip", "BLEND": "Blend"}.get(material.get("alphaMode", "OPAQUE"))
            if alpha_mode is None:
                raise ValueError("alphaMode должен быть OPAQUE/MASK/BLEND")
            if maps.get("Normal") and self.glb is None and ("normalGreenFlip" not in material or not material.get("normalConvention")):
                raise ValueError("FBX Normal требует normalConvention и явный normalGreenFlip")
            paths, import_policy = {}, {}
            for role, image in (("BaseColor", base), ("Normal", normal), ("MetallicSmoothness", ms), ("AO", ao)):
                path = self.target / "textures" / f"{prefix}_{role}.png"
                image.save(path)
                paths[role] = str(path.relative_to(self.target))
                import_policy[role] = {"sRGBTexture": role == "BaseColor", "alphaSource": "FromInput",
                                       "alphaIsTransparency": role == "BaseColor" and alpha_mode != "Opaque",
                                       "textureType": "NormalMap" if role == "Normal" else "Default",
                                       "flipGreenChannel": material.get("normalGreenFlip", False) if role == "Normal" else False,
                                       "compression": "Uncompressed", "alphaMeaning": "smoothness-data" if role == "MetallicSmoothness" else "source-or-opaque"}
            if material.get("doubleSided"):
                self.blockers.append(f"Материал {index}: doubleSided требует shader/culling настройки")
            output.append({"name": name, "stagedName": prefix, "gltfMaterialIndex": material.get("gltfMaterialIndex"),
                           "maps": paths, "alphaMode": alpha_mode, "cutoff": factor(material.get("alphaCutoff", .5), "alphaCutoff"),
                           "normalStrength": factor(material.get("normalStrength", 1), "normalStrength", 100),
                           "normalConvention": material.get("normalConvention", "not-applicable"),
                           "occlusionStrength": factor(material.get("occlusionStrength", 1), "occlusionStrength"),
                           "doubleSided": material.get("doubleSided", False), "textureSlots": material.get("textureSlots", {}),
                           "factorsBaked": {"baseColor": color, "metallic": metal_factor, "roughness": rough_factor},
                           "unityTextureImport": import_policy})
        return output

    def run(self):
        source = source_ref(self.manifest["source"], self.asset_root)
        for name in ("ready", "passport"):
            ref = source_ref(self.manifest[name], self.asset_root)
            json.loads(ref.read_text(encoding="utf-8"))
            self.copy(ref, self.target / "provenance" / (name.upper() + ".json"))
        staged_source = self.copy(source, self.target / "source" / source.relative_to(self.asset_root))
        if source.suffix.lower() == ".zip":
            self.boundary = self.target / "source/extracted"
            unpack(staged_source, self.boundary)
            self.model = checked_file(under(self.boundary / local_uri(self.manifest["modelMember"]), self.boundary))
            model = self.model
        else:
            self.boundary, self.model, model = self.asset_root, source, staged_source
        suffix = self.model.suffix.lower()
        if suffix == ".glb":
            self.glb = Glb(self.model, self.boundary, lambda p: self.copy(p, self.target / "source" / p.relative_to(self.asset_root))
                           if self.boundary == self.asset_root else None)
            inspection, entries = self.glb.summary(), self.glb_materials()
            self.blockers.append("GLB не конвертирован: Unity glTF importer либо проверенный FBX-export ещё необходим")
        elif suffix == ".fbx":
            inspection, entries = inspect_fbx(self.model), self.manifest.get("materials")
            if not entries:
                raise ValueError("Для FBX необходимы явные materials/maps; ссылки FBX не угадываются")
            self.blockers.append("FBX geometry/material binding/единицы/оси ещё не проверены в Unity")
        else:
            raise ValueError("Поддерживаются GLB/FBX либо ZIP с явным modelMember")
        materials = self.materials(entries)
        write_json(self.target / "MATERIALS.json", {"schemaVersion": 1, "materials": materials})
        write_json(self.target / "INSPECTION.json", inspection)
        report = {"schemaVersion": 1, "assetId": self.manifest["assetId"], "version": self.manifest["version"],
                  "status": "staged-not-unity-verified", "model": str(model.relative_to(self.target)),
                  "transform": self.manifest["transform"], "targetAxes": {"up": "+Y", "forward": "+Z", "handedness": "left"},
                  "itemMapping": self.manifest.get("itemMapping", []), "materials": "MATERIALS.json", "inspection": "INSPECTION.json",
                  "provenanceStatus": self.manifest.get("provenanceStatus", {"licenseConfirmed": False, "taskId": "unknown", "taskIdConfirmed": False}),
                  "sourceFiles": self.provenance, "textureSources": self.textures,
                  "unityVerified": False, "inGameVerified": False, "ownerAccepted": False,
                  "blockers": sorted(set(self.blockers)), "limitations": [
                      "Геометрия, масштаб, pivot, UV/LOD/коллизии и скрытые поверхности не проверены",
                      "S3ApprovedItemImporter frozen ItemsV2 не читает этот staging manifest без отдельной адаптации",
                      "Alpha metallic-smoothness — данные; не включать alphaIsTransparency для этой карты",
                      "Исходники сохранены; преобразованы только производные PNG, координаты модели не менялись"]}
        write_json(self.target / "STAGING.json", report)
        files = [{"path": str(p.relative_to(self.target)), "sha256": digest(p)} for p in sorted(self.target.rglob("*")) if p.is_file()]
        write_json(self.target / "FILES.json", {"files": files})
        print(json.dumps({"status": report["status"], "path": relative(self.target), "materials": len(materials),
                          "blockers": len(report["blockers"]), "unityVerified": False}, ensure_ascii=False))


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    group = parser.add_mutually_exclusive_group(required=True)
    group.add_argument("--manifest", type=Path, help="Локальный manifest schemaVersion=1 с SHA256 и явным transform")
    group.add_argument("--inspect", type=Path, help="Только чтение GLB/FBX/ZIP; не создаёт staging")
    parser.add_argument("--output", type=Path, help="Новый каталог внутри work/meshy-import/staged; существующий не перезаписывается")
    args = parser.parse_args()
    if args.inspect:
        path = checked_file(under(args.inspect, SOURCES))
        if path.suffix.lower() == ".glb":
            result = Glb(path, SOURCES).summary()
        elif path.suffix.lower() == ".fbx":
            result = inspect_fbx(path)
        elif path.suffix.lower() == ".zip":
            with zipfile.ZipFile(path) as archive:
                result = {"format": "zip", "models": [x.filename for x in archive.infolist() if Path(x.filename).suffix.lower() in (".glb", ".fbx")],
                          "entries": len(archive.infolist()), "unpackedBytes": sum(x.file_size for x in archive.infolist()), "extracted": False}
        else:
            raise ValueError("Для --inspect поддерживаются GLB/FBX/ZIP")
        print(json.dumps(result, ensure_ascii=False, indent=2))
        return
    manifest_path = checked_file(args.manifest.resolve())
    manifest = json.loads(manifest_path.read_text(encoding="utf-8"))
    if manifest.get("schemaVersion") != 1:
        raise ValueError("Ожидается schemaVersion=1")
    for field in ("assetId", "version"):
        if not re.fullmatch(r"[A-Za-z0-9][A-Za-z0-9_-]{0,79}", manifest[field]):
            raise ValueError("Недопустимый " + field)
    transform_contract(manifest.get("transform"))
    asset_root = under(SOURCES / manifest["assetId"] / manifest["version"], SOURCES)
    for name in ("source", "ready", "passport"):
        source_ref(manifest[name], asset_root)
    target = under(args.output or STAGING / manifest["assetId"] / manifest["version"], STAGING)
    if target == STAGING.resolve() or target.exists():
        raise ValueError("Нужен новый отдельный staging-каталог: " + str(target))
    target.mkdir(parents=True)
    try:
        shutil.copyfile(manifest_path, target / "REQUEST.json")
        Stage(manifest, target, asset_root).run()
    except Exception as error:
        write_json(target / "STAGING-FAILED.json", {"status": "failed", "error": str(error), "unityVerified": False})
        raise


if __name__ == "__main__":
    try:
        main()
    except (ValueError, KeyError, IndexError, TypeError, OSError, zipfile.BadZipFile, struct.error) as error:
        print("Ошибка: " + str(error), file=sys.stderr)
        sys.exit(2)
