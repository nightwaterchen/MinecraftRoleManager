import { world, system, BlockPermutation, ItemStack, StructureSaveMode, GameMode } from "@minecraft/server";
import { ActionFormData, MessageFormData, ModalFormData } from "@minecraft/server-ui";
import { catalog } from "./catalog.js";
import { bounds, end, positions, outline, deploymentOrigin } from "./logic.js";

const SELECTION = "housebridge:selection";
const UNDO = "housebridge:undo";
const REGION = "housebridge:region_";
const MARKER = "HouseBridge:selector:v1";
let busy = false;
const forms = new Set();
const message = (player, text) => { try { player.sendMessage("§6[房屋搬家] §r" + text); } catch { /* Player disconnected. */ } };
function read(player, key) {
    const value = player.getDynamicProperty(key);
    return typeof value === "string" ? JSON.parse(value) : undefined;
}
function regionKey(record) { return REGION + record.backup.slice("housebridge:".length); }
function recordBox(record) { return bounds(record.origin, end(record.origin, record.size)); }
function checkOverlap(dimension, box, ownRecord) {
    for (const key of world.getDynamicPropertyIds()) {
        if (!key.startsWith(REGION) || key === ownRecord) continue;
        const other = read(world, key);
        if (!other || other.dimension !== dimension.id) continue;
        const area = recordBox(other);
        if (["x", "y", "z"].every(axis => box.min[axis] <= area.max[axis] && area.min[axis] <= box.max[axis])) {
            throw new Error("区域与另一次可撤回的房屋部署重叠，请先处理那次部署");
        }
    }
}
function wand(item) { return item?.typeId === "minecraft:stick" && item.getLore().includes(MARKER); }
function dimNumber(id) {
    if (id === "minecraft:overworld") return 0;
    if (id === "minecraft:nether") return 1;
    if (id === "minecraft:the_end") return 2;
    throw new Error("此维度暂不支持");
}
function unique(prefix) { return `housebridge:${prefix}_${Date.now()}_${Math.floor(Math.random() * 1000000)}`; }
async function scan(dimension, box, ignore) {
    let occupied = 0, processed = 0;
    for (const p of positions(box)) {
        const block = dimension.getBlock(p);
        if (!block) throw new Error("区域有未加载区块，请靠近选区并等待加载");
        if (!block.isAir && !(ignore && p.x === ignore.x && p.y === ignore.y && p.z === ignore.z)) occupied++;
        if (++processed % 2048 === 0) await system.waitTicks(1);
    }
    return occupied;
}
function draw(dimension, box) {
    for (const p of outline(box)) {
        try { dimension.spawnParticle("minecraft:basic_flame_particle", p); } catch { /* Unloaded edge. */ }
    }
}
async function menu(player) {
    const selected = read(player, SELECTION);
    const ready = selected?.a && selected?.b;
    const body = ready ? `选区 ${JSON.stringify(selected.a)} → ${JSON.stringify(selected.b)}\n${selected.dimension}\n方块和箱内物品会保存；不包含生物、画和盔甲架。` : "持选区工具依次右键两个角。潜行右键打开此菜单。";
    const form = new ActionFormData().title("房屋搬家").body(body)
        .button("保存当前选区").button("调整两角坐标").button("清除选区").button("撤回上一次部署");
    const result = await form.show(player);
    if (result.canceled) return;
    if (result.selection === 2) { player.setDynamicProperty(SELECTION, undefined); message(player, "选区已清除"); return; }
    if (result.selection === 3) { await undo(player); return; }
    if (!ready) throw new Error("请先选择两个角");
    if (result.selection === 1) {
        const adjusted = await new ModalFormData().title("调整房屋范围")
            .textField("第一角 X Y Z", "例如 10 64 -20", { defaultValue: `${selected.a.x} ${selected.a.y} ${selected.a.z}` })
            .textField("第二角 X Y Z", "例如 20 74 -10", { defaultValue: `${selected.b.x} ${selected.b.y} ${selected.b.z}` }).show(player);
        if (adjusted.canceled) return;
        const parse = value => { const a = String(value).trim().split(/\s+/).map(Number); if (a.length !== 3 || a.some(n => !Number.isInteger(n))) throw new Error("请输入三个整数坐标"); return { x: a[0], y: a[1], z: a[2] }; };
        selected.a = parse(adjusted.formValues[0]); selected.b = parse(adjusted.formValues[1]); bounds(selected.a, selected.b);
        player.setDynamicProperty(SELECTION, JSON.stringify(selected)); message(player, "范围已调整，潜行右键可保存"); return;
    }
    if (busy) throw new Error("另一项房屋操作正在进行，请稍后重试");
    busy = true;
    try {
        const box = bounds(selected.a, selected.b); const dimension = world.getDimension(selected.dimension);
        await scan(dimension, box);
        const id = unique(`selection_${dimNumber(selected.dimension)}`);
        world.structureManager.createFromWorld(id, dimension, box.min, box.max, { includeBlocks: true, includeEntities: false, saveMode: StructureSaveMode.World });
        message(player, `已保存 ${id}\n保存退出世界后，在后端“列出游戏内选区”中提取房屋包。`);
    } finally { busy = false; }
}
async function deploy(player, dimension, marker, identifier) {
    const house = catalog[identifier];
    if (!house) throw new Error("房屋目录中找不到此部署方块");
    if (busy) throw new Error("另一项房屋操作正在进行，请稍后右键部署方块");
    const origin = deploymentOrigin(marker, player.location.y, house);
    const box = bounds(origin, end(origin, house.size));
    draw(dimension, box);
    let occupied;
    busy = true;
    try {
        for (const state of house.states) BlockPermutation.resolve(state.name, state.states);
        if (!world.structureManager.get(house.structure)) throw new Error("房屋结构未加载，检查行为包是否启用");
        occupied = await scan(dimension, box, marker);
    } finally { busy = false; }
    const placement = house.standingOffset == null ? "方块是房屋最低的西北角，向东、向上、向南展开。" :
        `地基对齐脚底 Y=${origin.y + house.standingOffset}，底部 Y=${origin.y}。只清空屋内空间，跳过屋外与被剔除的地形。`;
    const air = house.standingOffset != null ? "" : house.includesAir ? "房屋内的空气也会清空目标。" : "源空气位置跳过。";
    const result = await new MessageFormData().title(`部署 · ${house.name}`)
        .body(`尺寸 ${house.size.x}×${house.size.y}×${house.size.z}\n${placement}\n区域已有 ${occupied} 个非空气方块，房屋写入的位置将被覆盖。${air}\n部署前保存区域备份，可用选区工具撤回最近一次部署。`)
        .button1("保留方块，暂不部署").button2("备份并部署").show(player);
    if (result.canceled || result.selection !== 1) return;
    if (busy) throw new Error("另一项操作正在进行，请稍后重试");
    if (dimension.getBlock(marker)?.typeId !== identifier) throw new Error("部署方块已移动，请重新放置");
    busy = true;
    let backup, changed = false;
    let previous, journal;
    try {
        previous = read(player, UNDO);
        if (previous?.phase) throw new Error("请先处理上次撤回，再部署新房屋");
        await scan(dimension, box, marker);
        if (dimension.getBlock(marker)?.typeId !== identifier) throw new Error("部署方块已移动，请重新放置");
        if (player.dimension.id !== dimension.id) throw new Error("请返回部署方块所在维度");
        checkOverlap(dimension, box, previous && regionKey(previous));
        checkOverlap(dimension, bounds(marker, marker), previous && regionKey(previous));
        dimension.getBlock(marker).setType("minecraft:air"); changed = true;
        backup = unique("backup");
        world.structureManager.createFromWorld(backup, dimension, box.min, box.max, { includeBlocks: true, includeEntities: false, saveMode: StructureSaveMode.World });
        journal = { backup, dimension: dimension.id, origin, size: house.size, identifier, refund: player.getGameMode() !== GameMode.Creative };
        world.setDynamicProperty(regionKey(journal), JSON.stringify(journal));
        player.setDynamicProperty(UNDO, JSON.stringify(journal));
        world.structureManager.place(house.structure, dimension, origin, { includeBlocks: true, includeEntities: false });
        if (previous?.backup) {
            try {
                world.setDynamicProperty(regionKey(previous), undefined);
                world.structureManager.delete(previous.backup);
            } catch { /* Keep backup if cleanup fails. */ }
        }
        message(player, "房屋已部署。潜行右键选区工具可撤回；下一次部署会替换本次撤回记录。");
    } catch (error) {
        if (changed) {
            try {
                if (backup && world.structureManager.get(backup)) world.structureManager.place(backup, dimension, origin, { includeEntities: false });
                dimension.getBlock(marker).setType(identifier);
                player.setDynamicProperty(UNDO, previous ? JSON.stringify(previous) : undefined);
                if (journal) world.setDynamicProperty(regionKey(journal), undefined);
                if (backup) world.structureManager.delete(backup);
            } catch { message(player, "自动恢复未完成，保留了区域备份；请先退出并保留此存档副本。"); }
        }
        throw error;
    } finally { busy = false; }
}
async function undo(player) {
    const record = read(player, UNDO);
    if (!record) throw new Error("没有可以撤回的部署");
    if (busy) throw new Error("另一项房屋操作正在进行");
    const dimension = world.getDimension(record.dimension);
    if (player.dimension.id !== dimension.id) throw new Error("请返回部署所在维度再撤回或领取返还物品");
    if (record.phase === "restoring") throw new Error(`上次恢复未能确认，请保留世界副本及现场备份 ${record.recovery}`);
    const legacy = !read(world, regionKey(record));
    const answer = await new MessageFormData().title("撤回房屋部署")
        .body(record.phase === "refund" ? "区域已经恢复。继续领取返还的部署方块。" :
            "将整个区域恢复到部署前。部署后的修改和箱内物品会被覆盖。" +
            (legacy ? "这是一条旧记录，无法确认其他旧部署是否重叠。继续前会保存整个当前区域作为现场备份。" : ""))
        .button1("取消").button2(record.phase === "refund" ? "领取部署方块" : "备份并恢复区域").show(player);
    if (answer.canceled || answer.selection !== 1) return;
    if (busy) throw new Error("另一项操作正在进行");
    busy = true;
    try {
        if (!record.phase) {
            const box = recordBox(record);
            checkOverlap(dimension, box, regionKey(record));
            await scan(dimension, box);
            if (player.dimension.id !== dimension.id) throw new Error("请返回部署所在维度再撤回");
            if (!world.structureManager.get(record.backup)) throw new Error("撤回备份不存在");
            record.recovery = unique("undo_recovery");
            world.structureManager.createFromWorld(record.recovery, dimension, box.min, box.max, { includeBlocks: true, includeEntities: false, saveMode: StructureSaveMode.World });
            record.phase = "restoring";
            player.setDynamicProperty(UNDO, JSON.stringify(record));
            world.structureManager.place(record.backup, dimension, record.origin, { includeBlocks: true, includeEntities: false });
            record.phase = "refund";
            player.setDynamicProperty(UNDO, JSON.stringify(record));
        }
        world.setDynamicProperty(regionKey(record), undefined);
        if (player.dimension.id !== dimension.id) throw new Error("请返回部署所在维度再领取返还物品");
        try {
            if (record.refund) {
                const item = new ItemStack(record.identifier, 1);
                const container = player.getComponent("minecraft:inventory")?.container;
                const remainder = container ? container.addItem(item) : item;
                if (remainder) player.dimension.spawnItem(remainder, player.location);
            }
        } catch (error) {
            throw new Error(`区域已恢复，返还失败，请再次领取：${error.message ?? String(error)}`);
        }
        player.setDynamicProperty(UNDO, undefined);
        try { world.structureManager.delete(record.backup); } catch { /* Keep backup if deletion fails. */ }
        message(player, `区域已恢复，部署方块已返还（创造模式不额外返还）。撤回前的现场备份：${record.recovery}`);
    } finally { busy = false; }
}
function run(player, action) {
    if (forms.has(player.id)) return;
    forms.add(player.id);
    system.run(() => Promise.resolve().then(action).catch(e => message(player, e.message ?? String(e))).finally(() => forms.delete(player.id)));
}
world.beforeEvents.playerInteractWithBlock.subscribe(event => {
    const { player, block, itemStack } = event;
    if (catalog[block.typeId]) {
        event.cancel = true;
        if (event.isFirstEvent) { const p = { ...block.location }, dimension = block.dimension, id = block.typeId; run(player, () => deploy(player, dimension, p, id)); }
        return;
    }
    if (!wand(itemStack)) return;
    event.cancel = true;
    if (!event.isFirstEvent) return;
    if (player.isSneaking) { run(player, () => menu(player)); return; }
    const p = { ...block.location }, dimension = block.dimension.id;
    run(player, async () => {
        const old = read(player, SELECTION);
        const selection = old?.a && !old?.b && old.dimension === dimension ? { ...old, b: p } : { a: p, dimension };
        if (selection.b) bounds(selection.a, selection.b);
        player.setDynamicProperty(SELECTION, JSON.stringify(selection));
        message(player, selection.b ? "第二角已选择。潜行右键打开保存、调整与撤回菜单。" : "第一角已选择，再右键另一个角。");
    });
});
world.afterEvents.playerPlaceBlock.subscribe(event => {
    const id = event.block.typeId;
    if (!catalog[id]) return;
    const origin = { ...event.block.location }, dimension = event.block.dimension;
    run(event.player, () => deploy(event.player, dimension, origin, id));
});
system.runInterval(() => {
    for (const player of world.getAllPlayers()) {
        try {
            const selection = read(player, SELECTION);
            if (selection?.a && selection?.b && selection.dimension === player.dimension.id) draw(player.dimension, bounds(selection.a, selection.b));
        } catch { /* Incomplete or unavailable player selection. */ }
    }
}, 20);
