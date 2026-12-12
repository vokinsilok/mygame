"""Только immutable R4 двух известных путей; исходный валидатор проверяет current-derived report."""
from pathlib import Path
import copy
import hashlib
import json
import os
import stat

ROOT = Path('/Users/vokinsilok/DevGame')
HERE = ROOT/'work/s3-t3-load/current63-layout-physical-carry-staged'
ORIGINAL = ROOT/'work/s3-t3-load/load-sites-s3b-r4.json'
ORIGINAL_SHA = '674c4bd6b3919e27e9314c17e84c5f21f5bb1bd3e4a1ea021d694da18f9230d9'
CARRY = HERE/'carry.json'
CARRY_SHA = 'dadad1a90421d8ee7ed7d1316e3271e74071a60461b1a1d1e0da5179df3b17fc'
DERIVED = HERE/'validated-current-report65.json'
DERIVED_SHA = '46bed1626ea5d51abe304aef775bad2590abe75e71257b96f98794e60a9d4189'
PRIVATE = ROOT/'work/s3-t3-stand/stands/t3-load-meshy-r1/private'
SCENE = 'Assets/DevGame/S3/Scenes/S3_Meshy_S3B.unity'

def need(value, code):
    if not value:
        raise ValueError(code)

def unique(pairs):
    result = {}
    for key, value in pairs:
        need(key not in result, 'CARRY_DUPLICATE_JSON_KEY')
        result[key] = value
    return result

def raw(path, maximum=1048576, private=False):
    path = Path(path)
    need(path.is_absolute() and '..' not in path.parts and
         not any(p.is_symlink() for p in (path, *path.parents)), 'CARRY_ABSOLUTE_NO_SYMLINK')
    fd = os.open(path, os.O_RDONLY | os.O_NOFOLLOW)
    with os.fdopen(fd, 'rb') as stream:
        info = os.fstat(stream.fileno())
        need(stat.S_ISREG(info.st_mode) and info.st_uid == os.getuid() and info.st_nlink == 1
             and 2 <= info.st_size <= maximum and
             (not private or stat.S_IMODE(info.st_mode) == 0o600), 'CARRY_OWN_BOUNDED_FILE')
        value = stream.read(maximum+1)
    need(len(value) <= maximum, 'CARRY_READ_BOUND')
    return value

def digest(path):
    return hashlib.sha256(raw(path, 32*1048576)).hexdigest()

def read(path, expected, private=False):
    value = raw(path, private=private)
    need(hashlib.sha256(value).hexdigest() == expected, 'CARRY_EXACT_INPUT_PIN')
    return json.loads(value, object_pairs_hook=unique,
                      parse_constant=lambda _: need(False, 'CARRY_NONFINITE_JSON'))

def make_validator(production_validator):
    original = read(ORIGINAL, ORIGINAL_SHA)
    carry = read(CARRY, CARRY_SHA)
    derived = read(DERIVED, DERIVED_SHA)
    need(carry['status'] == 'SOURCE_PHYSICAL_EQUIVALENCE_LAYOUT_CARRY_NOT_NEW_EDITOR_RUN'
         and carry['layout'] == {'path':str(ORIGINAL), 'sha256':ORIGINAL_SHA}
         and original['author_sha_before'] == original['author_sha_after'] == carry['base_scene_hashes'],
         'CARRY_ORIGINAL_EDITOR_IDENTITY')
    current = {name:digest(ROOT/'apps/unity/DevGame'/name) for name in carry['base_scene_hashes']}
    need(len(current) == 4 and current == carry['current_scene_hashes']
         and carry['current_scene'] == {'path':str(ROOT/'apps/unity/DevGame'/SCENE), 'sha256':current[SCENE]},
         'CARRY_CURRENT_FOUR_SCENES')
    for key in ('base_scene','tree_scene','current_scene','renderer_only_audit','physical_before','physical_after'):
        ref = carry[key]
        need(digest(Path(ref['path'])) == ref['sha256'], 'CARRY_PHYSICAL_INPUT_EXACT')
    audit = read(Path(carry['renderer_only_audit']['path']), carry['renderer_only_audit']['sha256'])
    need(audit['existing_scene_docs_retained'] == 3078 and audit['deleted_docs'] == []
         and audit['one_existing_changed_doc_type'] == 1001
         and audit['added_overrides39_all_mEnabled0'] is True and audit['all_original_overrides_exact'] is True
         and set(audit['new_docs_types']) == {'1','4','23','33','205'}
         and set(audit['verified_disabled_source_component_types']) == {'23','205'}
         and audit['physics_before_after_byteexact'] is True
         and carry['physical_maps_byteexact'] is True and carry['physical_map_lines'] == 1700
         and carry['physical_before']['sha256'] == carry['physical_after']['sha256']
         and carry['single_sky_reference_reverse_recovers_tree_scene'] is True
         and carry['fresh_editor_layout_or_runtime_capacity_claimed'] is False, 'CARRY_RENDER_ONLY_PHYSICS')
    tree_bytes = raw(Path(carry['tree_scene']['path']), 32*1048576)
    current_bytes = raw(Path(carry['current_scene']['path']), 32*1048576)
    sky = b'e2a262b1e7d7a8b955239090b614657c'
    need(current_bytes.count(sky) == 1 and
         current_bytes.replace(sky, b'0a3398bda5f9a4f63bcd3742dcce4319') == tree_bytes,
         'CARRY_ONLY_SKY_REFERENCE_AFTER_TREE')
    expected = copy.deepcopy(original)
    expected['author_sha_before'] = copy.deepcopy(current)
    expected['author_sha_after'] = copy.deepcopy(current)
    need(derived == expected, 'CARRY_ONLY_TWO_AUTHOR_MAPS_DERIVED')
    # Полный неизменённый production validator проверяет current scene, контракт,
    # все кандидаты/координаты/капсулу/проходы/spacing. Timestamp остаётся исходным.
    checked, checked_sha = production_validator(DERIVED, DERIVED_SHA)
    need(checked == derived and checked_sha == DERIVED_SHA, 'CARRY_FULL_PRODUCTION_VALIDATOR')

    def validate(path, expected_sha256=None):
        path = Path(path).absolute()
        if path not in (ORIGINAL, PRIVATE/'load-sites.json'):
            return production_validator(path, expected_sha256)
        need(expected_sha256 == ORIGINAL_SHA and digest(ORIGINAL) == ORIGINAL_SHA
             and digest(CARRY) == CARRY_SHA and digest(DERIVED) == DERIVED_SHA,
             'CARRY_ONLY_EXACT_ORIGINAL_R4')
        stored = read(path, ORIGINAL_SHA, private=path.parent == PRIVATE)
        need(stored == original, 'CARRY_STORED_REPORT_UNCHANGED')
        if path.parent == PRIVATE:
            population = read(PRIVATE/'population.json',
                '5df0469ebb082a39f64c68c8d31c1809fa9a175a7746d1b9181390b874f9ae5f', private=True)
            config = json.loads(raw(PRIVATE/'config.json', private=True), object_pairs_hook=unique, parse_constant=lambda _: need(False, 'CARRY_NONFINITE_CONFIG'))
            need(config['purpose'] == population['purpose'] == 'devgame-s3-qa-v1'
                 and config['run'] == 't3-load-meshy-r1' and config['ready'] is True
                 and config['run_id'] == population['run_id'] == 'bc9ee4be9d0d45328050e01786dadb67'
                 and config['server'] == population['server_id'] == '8c602664-a183-4e3e-8b49-37dc65132e67'
                 and config['load_sites_sha256'] == population['load_sites_sha256'] == ORIGINAL_SHA
                 and config['load_sites_scene_sha256'] == population['load_sites_scene_sha256'] == original['author_sha_before'][SCENE]
                 and population['seeded'] is True and len(population['accounts']) == 50,
                 'CARRY_FIXED_SAVED_R1_METADATA')
        # Сохранённые identity/hash/scene metadata возвращаются без изменения;
        # physics equivalence подтверждена отдельно, никаких reseed/DB writes.
        return copy.deepcopy(stored), ORIGINAL_SHA
    return validate
