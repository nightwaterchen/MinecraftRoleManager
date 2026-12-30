import test from "node:test";
import assert from "node:assert/strict";
import fs from "node:fs/promises";
import vm from "node:vm";
import { bounds, positions } from "../scripts/logic.js";

test("selection bounds are inclusive, handle negative coordinates and reject oversize", () => {
    const b = bounds({ x: 2, y: 4, z: -3 }, { x: -2, y: 1, z: -5 });
    assert.equal(b.volume, 60); assert.equal([...positions(b)].length, 60);
    assert.throws(() => bounds({ x: 0, y: 0, z: 0 }, { x: 64, y: 0, z: 0 }));
    assert.throws(() => bounds({ x: 0.5, y: 0, z: 0 }, { x: 1, y: 1, z: 1 }));
});
async function setup({ failPlace = false, loaded = true, occupied = false, cancel = false, standingOffset = null, worldProperties = new Map() } = {}) {
    const placed = [], saved = [], deleted = [], responses = [], messages = [], properties = new Map(), forms = [];
    const hooks = {}, identifier = "housebridge:hfixture";
    const catalog = { [identifier]: { name: "House", structure: "housebridge:fixture", size: { x: 2, y: 2, z: 2 }, states: [{ name: "minecraft:stone", states: {} }], includesAir: true, standingOffset } };
    const blocks = new Map();
    const dimension = { id: "minecraft:overworld", spawnParticle() {}, spawnItem() {}, getBlock(p) {
        if (!loaded) return undefined;
        const key = JSON.stringify(p);
        if (!blocks.has(key)) blocks.set(key, { typeId: occupied ? "minecraft:stone" : "minecraft:air", get isAir() { return this.typeId === "minecraft:air"; }, location: p, dimension, setType(t) { this.typeId = t; } });
        return blocks.get(key);
    } };
    const origin = { x: 0, y: 64, z: 0 };
    const manager = { get(id) { return id === "housebridge:fixture" || saved.includes(id) ? { id } : undefined; },
        createFromWorld(id, dim, min, max, options) { assert.equal(options.includeEntities, false); saved.push(id); return { id }; },
        place(id) { placed.push(id); if (failPlace && id === "housebridge:fixture") throw new Error("Simulated engine failure"); },
        delete(id) { deleted.push(id); }
    };
    const player = { id: "p1", dimension, location: origin, isSneaking: false, getGameMode() { return "survival"; }, getDynamicProperty(k) { return properties.get(k); }, setDynamicProperty(k, v) { properties.set(k, v); }, sendMessage(t) { messages.push(t); }, getComponent() { return { container: { addItem(i) { responses.push(i); } } }; } };
    class Form {
        title() { return this; } body(value) { this.text = value; return this; } button() { return this; } button1() { return this; } button2() { return this; } textField() { return this; }
        async show() { forms.push(this.text); return { canceled: cancel, selection: responses.shift() ?? 1 }; }
    }
    class Item { constructor(id, count) { this.typeId = id; this.amount = count; } }
    const modules = {
        "@minecraft/server": { world: { structureManager: manager, getDimension: () => dimension, getAllPlayers: () => [], getDynamicProperty: k => worldProperties.get(k), getDynamicPropertyIds: () => [...worldProperties.keys()], setDynamicProperty(k, v) { if (v === undefined) worldProperties.delete(k); else worldProperties.set(k, v); }, beforeEvents: { playerInteractWithBlock: { subscribe(fn) { hooks.interact = fn; } } }, afterEvents: { playerPlaceBlock: { subscribe(fn) { hooks.place = fn; } } } },
            system: { run(fn) { fn(); }, waitTicks: async () => {}, runInterval() {} }, BlockPermutation: { resolve: () => ({}) }, ItemStack: Item, StructureSaveMode: { World: "World" }, GameMode: { Creative: "creative" } },
        "@minecraft/server-ui": { ActionFormData: Form, MessageFormData: Form, ModalFormData: Form }, "./catalog.js": { catalog }
    };
    const context = vm.createContext({ console, Date, Math, Set, Map, Promise });
    const main = new vm.SourceTextModule(await fs.readFile(new URL("../scripts/main.js", import.meta.url), "utf8"), { context });
    await main.link(async name => {
        if (name === "./logic.js") return new vm.SourceTextModule(await fs.readFile(new URL("../scripts/logic.js", import.meta.url), "utf8"), { context });
        const values = modules[name]; return new vm.SyntheticModule(Object.keys(values), function () { for (const [k, v] of Object.entries(values)) this.setExport(k, v); }, { context });
    });
    await main.evaluate();
    const flush = () => new Promise(resolve => setImmediate(resolve));
    async function deploy() { const block = loaded ? dimension.getBlock(origin) : { location: origin, dimension, typeId: identifier }; block.typeId = identifier; hooks.place({ player, block }); await flush(); }
    async function undo() {
        player.isSneaking = true; responses.splice(0, responses.length, 3, 1);
        hooks.interact({ player, block: dimension.getBlock({ x: 9, y: 64, z: 9 }), itemStack: { typeId: "minecraft:stick", getLore: () => ["HouseBridge:selector:v1"] }, isFirstEvent: true });
        await flush();
    }
    return { deploy, undo, manager, worldProperties, placed, saved, deleted, messages, properties, forms, hooks, player, dimension, origin, flush, responses };
}
test("placement confirms, saves backup before deploying, and persists undo", async () => {
    const t = await setup({ occupied: true }); await t.deploy();
    assert.equal(t.saved.length, 1); assert.deepEqual(t.placed, ["housebridge:fixture"]);
    assert.match(t.forms[0], /7 个/); assert.ok(t.properties.get("housebridge:undo"));
});
test("standing height is independent of marker Y and rollback restores the actual marker", async () => {
    for (const failPlace of [false,true]) {
        const t = await setup({ standingOffset: 2, failPlace });
        t.player.location = { ...t.origin, y: -10.25 };
        await t.deploy();
        if (failPlace) {
            assert.equal(t.dimension.getBlock(t.origin).typeId,"housebridge:hfixture");
            assert.equal(t.properties.get("housebridge:undo"),undefined);
        } else {
            assert.equal(t.dimension.getBlock(t.origin).typeId,"minecraft:air");
            assert.deepEqual(JSON.parse(t.properties.get("housebridge:undo")).origin,{ ...t.origin, y: -13 });
            assert.match(t.forms[0], /脚底 Y=-11/);
        }
    }
});
test("cancel or unloaded destination never writes structure data", async () => {
    for (const options of [{ cancel: true }, { loaded: false }]) {
        const t = await setup(options); await t.deploy(); assert.equal(t.saved.length, 0); assert.equal(t.placed.length, 0);
    }
});
test("engine placement failure restores backup and leaves deployment block available", async () => {
    const t = await setup({ failPlace: true }); await t.deploy();
    assert.equal(t.placed.length, 2); assert.ok(t.placed[1].startsWith("housebridge:backup_"));
    assert.equal(t.dimension.getBlock(t.origin).typeId, "housebridge:hfixture"); assert.equal(t.properties.get("housebridge:undo"), undefined);
});
test("visual selection uses both corners and persists native world structure", async () => {
    const t = await setup(); const wand = { typeId: "minecraft:stick", getLore: () => ["HouseBridge:selector:v1"] };
    for (const pos of [{ x: -1, y: 63, z: -1 }, { x: 1, y: 65, z: 1 }]) {
        const event = { player: t.player, block: t.dimension.getBlock(pos), itemStack: wand, isFirstEvent: true }; t.hooks.interact(event); await t.flush(); assert.equal(event.cancel, true);
    }
    t.player.isSneaking = true; t.responses.push(0);
    t.hooks.interact({ player: t.player, block: t.dimension.getBlock(t.origin), itemStack: wand, isFirstEvent: true }); await t.flush();
    assert.ok(t.saved[0].startsWith("housebridge:selection_0_"));
});
test("undo restores region and refunds one deployment item", async () => {
    const t = await setup(); await t.deploy(); await t.undo();
    assert.equal(t.placed.length, 2); assert.equal(t.properties.get("housebridge:undo"), undefined); assert.equal(t.responses.length, 1); assert.equal(t.responses[0].typeId, "housebridge:hfixture");
});

test("persistent deployment bounds protect offline players after a runtime restart", async () => {
    const first = await setup();
    await first.deploy();
    const second = await setup({ worldProperties: first.worldProperties });
    second.player.id = "p2";
    second.origin.x++; // The regions share just one slice. Neither origin matches the other.
    await second.deploy();
    assert.equal(second.saved.length, 0);
    assert.equal(second.placed.length, 0);
    assert.match(second.messages.at(-1), /重叠/);

    // A legacy record overlapping a registered deployment cannot overwrite it.
    const record = JSON.parse(first.properties.get("housebridge:undo"));
    second.properties.set("housebridge:undo", JSON.stringify({ ...record, backup: "housebridge:legacy" }));
    await second.undo();
    assert.equal(second.saved.length, 0);
    assert.equal(second.placed.length, 0);
    assert.match(second.messages.at(-1), /重叠/);
});

test("legacy undo preserves a pre-restore copy of the entire region", async () => {
    const t = await setup();
    await t.deploy();
    t.worldProperties.clear();
    await t.undo();
    assert.match(t.forms.at(-1), /旧记录/);
    assert.match(t.saved[1], /^housebridge:undo_recovery_/);
    assert.equal(t.placed[1], t.saved[0]);
    assert.deepEqual(t.deleted, [t.saved[0]]);
});

test("failed pre-undo snapshot leaves the deployment and registration unchanged", async () => {
    const t = await setup();
    await t.deploy();
    const before = t.properties.get("housebridge:undo");
    t.manager.createFromWorld = () => { throw new Error("backup unavailable"); };
    await t.undo();
    assert.equal(t.properties.get("housebridge:undo"), before);
    assert.equal(t.worldProperties.size, 1);
    assert.equal(t.placed.length, 1);
    assert.deepEqual(t.deleted, []);
    assert.match(t.messages.at(-1), /backup unavailable/);
});

test("an interrupted restore keeps both snapshots and cannot replay or refund", async () => {
    const t = await setup();
    await t.deploy();
    let attempts = 0, refunds = 0;
    t.player.getComponent = () => ({ container: { addItem() { refunds++; } } });
    t.dimension.spawnItem = () => { refunds++; };
    t.manager.place = () => { attempts++; throw new Error("partial restore"); };
    await t.undo();
    const record = JSON.parse(t.properties.get("housebridge:undo"));
    assert.equal(record.phase, "restoring");
    assert.deepEqual(t.saved, [record.backup, record.recovery]);
    await t.undo();
    assert.ok(t.messages.at(-1).includes(record.recovery));
    assert.equal(attempts, 1);
    assert.equal(refunds, 0);
    assert.deepEqual(t.deleted, []);
    assert.equal(t.worldProperties.size, 1);
});

test("wrong dimension never restores terrain; failed full-inventory refund retries once", async () => {
    const t = await setup();
    await t.deploy();
    t.player.dimension = { id: "minecraft:nether" };
    await t.undo();
    assert.equal(t.placed.length, 1);
    assert.match(t.messages.at(-1), /返回部署所在维度/);

    t.player.dimension = t.dimension;
    t.player.getComponent = () => ({ container: { addItem: item => item } });
    let phaseDuringRefund;
    t.dimension.spawnItem = () => {
        phaseDuringRefund = JSON.parse(t.properties.get("housebridge:undo")).phase;
        throw new Error("spawn unavailable");
    };
    await t.undo();
    assert.equal(phaseDuringRefund, "refund");
    assert.equal(t.placed.length, 2);
    assert.equal(JSON.parse(t.properties.get("housebridge:undo")).phase, "refund");
    let drops = 0;
    t.dimension.spawnItem = (item, position) => {
        assert.equal(item.typeId, "housebridge:hfixture");
        assert.deepEqual(position, t.player.location);
        drops++;
    };
    await t.undo();
    await t.undo();
    assert.equal(t.placed.length, 2);
    assert.equal(drops, 1);
    assert.equal(t.properties.get("housebridge:undo"), undefined);
});

test("same player can replace the last deployment and release its previous registration", async () => {
    const t = await setup();
    await t.deploy();
    const previousKeys = [...t.worldProperties.keys()];
    await t.deploy();
    assert.equal(t.saved.length, 2);
    assert.equal(t.placed.length, 2);
    assert.equal(t.worldProperties.size, 1);
    assert.equal(t.worldProperties.has(previousKeys[0]), false);
    await t.undo();
    assert.equal(t.placed.at(-1), t.saved[1]);
    assert.equal(t.worldProperties.size, 0);
});
