"""从本机客户端、模组和启用的资源包预计算图纸色表。只在更新色表时需要 Pillow。"""
import argparse
import json
import zipfile
from functools import lru_cache
from io import BytesIO
from pathlib import Path

from PIL import Image

parser = argparse.ArgumentParser(description=__doc__)
parser.add_argument('archives', nargs='+', type=Path, help='按优先级从低到高排列的 jar、zip')
parser.add_argument('--sample', action='append', default=[], type=Path, help='从 house-blocks 结果补充模组方块名')
parser.add_argument('--output', type=Path, default=Path(__file__).resolve().parents[1] / 'frontend/terrain-palette.js')
args = parser.parse_args()
files = {}
for path in args.archives:
    archive = zipfile.ZipFile(path)
    for name in archive.namelist():
        if name.startswith(('assets/', 'data/')) and name.endswith(('.png', '.json')):
            files[name] = archive


def metadata(name):
    return json.loads(files[name].read(name)) if name in files else {}


@lru_cache(None)
def average(path):
    # 动画只取第一帧。半透明像素按不透明度加权。
    with Image.open(BytesIO(files[path].read(path))) as image:
        frame = image.crop((0, 0, image.width, min(image.height, image.width))).convert('RGBA')
    rgb = [0, 0, 0]
    weight = 0
    for count, (*pixel, alpha) in frame.getcolors(frame.width * frame.height):
        if alpha < 26:
            continue
        weight += alpha * count
        for i, value in enumerate(pixel):
            rgb[i] += value * alpha * count
    if weight:
        return ''.join(f'{int(c / weight + .5):02x}' for c in rgb)


# 模型没有通用面名、使用动态渲染或有多个部件时，选有代表性的材质。二元组依次为顶面和侧面。
special = {
    'cogwheel': 'cogwheel', 'clock_block': ('clock_side', 'clock_front'),
    'wild_onions': 'wild_onions_1', 'feeding_trough': ('trough_top', 'trough_side'),
    'potted_yellow_blossom_sapling': ('yellow_blossom_sapling', 'minecraft:flower_pot'),
    'potted_orange_blossom_sapling': ('orange_blossom_sapling', 'minecraft:flower_pot'),
    'grass_block': 'grass_block_top', 'podzol': ('podzol_top', 'podzol_side'),
    'wheat': 'wheat_stage7', 'carrots': 'carrots_stage3', 'potatoes': 'potatoes_stage3',
    'short_grass': 'short_grass', 'tall_grass': 'tall_grass_top',
    'stripped_spruce_wood': 'stripped_spruce_log', 'stripped_spruce_log': ('stripped_spruce_log_top', 'stripped_spruce_log'),
    'paper_wall': ('paper_wall_top', 'paper_wall'), 'paper_wall_big': ('paper_wall_top', 'paper_wall_big'),
    'spruce_door': ('spruce_door_top', 'spruce_door_bottom'), 'wall_torch': 'torch',
    'lootr_barrel': ('minecraft:barrel_top', 'minecraft:barrel_side'),
    'lootr_chest': 'minecraft:entity/chest/normal',
    'minecraft/crafting_table': ('minecraft:crafting_table_top', 'minecraft:crafting_table_side'),
    'farmland': ('farmland', 'dirt'), 'stone_brick_slab': 'stone_bricks', 'stone_brick_stairs': 'stone_bricks',
    'framed_glass_pane': 'framed_glass', 'oxidized_cut_copper_vertical_slab': 'minecraft:oxidized_cut_copper',
    'cut_ochrum_wall': 'palettes/stone_types/cut/ochrum_cut',
    'white_carpet': 'white_wool', 'black_carpet': 'black_wool', 'moss_carpet': 'moss_block',
    'flowering_azalea_leaf_carpet': 'minecraft:flowering_azalea_leaves', 'yellow_blossom_leaf_carpet': 'yellow_blossom_leaves',
    'yellow_blossom_hedge': 'yellow_blossom_leaves', 'bell': 'entity/bell/bell_body', 'bookshelf': ('oak_planks', 'bookshelf'),
    'red_bed': 'red_wool', 'brown_bed': 'brown_wool', 'green_bed': 'green_wool',
    'red_seat': 'minecraft:red_wool', 'brown_seat': 'minecraft:brown_wool',
    'potted_dandelion': ('dandelion', 'flower_pot'), 'potted_dark_oak_sapling': ('dark_oak_sapling', 'flower_pot'),
    'chest': 'entity/chest/normal', 'trapped_chest': 'entity/chest/trapped',
    'tall_seagrass': 'seagrass', 'water': 'water_still', 'bubble_column': 'water_still',
    'beetroots': 'beetroots_stage3', 'dirt_path': ('dirt_path_top', 'dirt_path_side'),
}


def material(block):
    ns, name = block.split(':', 1)
    fields = {}
    for suffix in ('', '_post', '_side', '_inventory'):
        model = metadata(f'assets/{ns}/models/block/{name}{suffix}.json')
        if model.get('textures'):
            fields = model['textures']
            break
    override = special.get(name)
    if not override and name.endswith(('_bed', '_carpet', '_seat')):
        override = 'minecraft:' + name.rsplit('_', 1)[0] + '_wool'
    if isinstance(override, str):
        override = (override, override)

    def face(index):
        keys = ['side', 'front', 'pane'] if index else ['top', 'end', 'up']
        candidates = [override[index]] if override else []
        for key in keys + ['all', 'texture', 'wall', 'particle', 'cross', 'layer0']:
            ref = fields.get(key, '')
            if ref.startswith('#'):
                ref = fields.get(ref[1:], '')
            if ref and not ref.startswith('#'):
                candidates.append(ref if ':' in ref else 'minecraft:' + ref)
                break
        for value in candidates + [name + ('_side' if index else '_top'), name]:
            domain, tex = value.split(':', 1) if ':' in value else (ns, value)
            if not tex.startswith(('entity/', 'block/')):
                tex = 'block/' + tex
            path = f'assets/{domain}/textures/{tex}.png'
            if path in files and (color := average(path)):
                return color

    top, side = face(0), face(1)
    if top or side:
        return top or side, side or top


def biome_colors():
    maps = {}
    for kind in ('grass', 'foliage'):
        path = f'assets/minecraft/textures/colormap/{kind}.png'
        maps[kind] = Image.open(BytesIO(files[path].read(path))).convert('RGB')
    for path in sorted(files):
        if not path.startswith('data/') or '/worldgen/biome/' not in path or not path.endswith('.json'):
            continue
        data = metadata(path)
        if not {'temperature', 'downfall', 'effects'} <= data.keys():
            continue
        temp = max(0, min(1, data['temperature']))
        humidity = temp * max(0, min(1, data['downfall']))
        colors = []
        for kind, image in maps.items():
            color = data['effects'].get(kind + '_color')
            if color is None:
                pixel = image.getpixel((int(255 * (1 - temp)), int(255 * (1 - humidity))))
                color = int.from_bytes(bytes(pixel), 'big')
            colors.append(f'{color & 0xffffff:06x}')
        colors.append(f"{data['effects'].get('water_color', 0x3f76e4) & 0xffffff:06x}")
        yield path[5:-5].replace('/worldgen/biome/', ':'), colors


blocks = {p.removeprefix('assets/minecraft/blockstates/')[:-5] for p in files if p.startswith('assets/minecraft/blockstates/') and p.endswith('.json')}
blocks = {'minecraft:' + n for n in blocks}
for sample in args.sample:
    data = json.loads(sample.read_text(encoding='utf-8-sig'))
    blocks.update(data.get('result', data)['palette'])
lines = ['// 由 tools/terrain_palette.py 生成。顶面、侧面取 sRGB 均色，省略与顶面相同的侧面。',
         'const TerrainPalette = {', '  blocks: {']
for block in sorted(blocks):
    pair = material(block)
    if pair:
        top, side = pair
        value = '0x' + top if top == side else f'[0x{top}, 0x{side}]'
        lines.append(f"    '{block}': {value},")
lines += ['  },', '  // 草、叶、水', '  biomes: {']
for biome, colors in biome_colors():
    lines.append(f"    '{biome}': [0x{', 0x'.join(colors)}],")
lines += ['  },', '};']
args.output.write_text('\n'.join(lines) + '\n', encoding='utf-8')
