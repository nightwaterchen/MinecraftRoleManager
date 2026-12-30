export function bounds(a, b) {
    const min = { x: 0, y: 0, z: 0 }, max = { x: 0, y: 0, z: 0 }, size = { x: 0, y: 0, z: 0 };
    for (const axis of ["x", "y", "z"]) {
        if (!Number.isInteger(a[axis]) || !Number.isInteger(b[axis])) throw new Error("选区坐标必须是整数");
        min[axis] = Math.min(a[axis], b[axis]);
        max[axis] = Math.max(a[axis], b[axis]);
        size[axis] = max[axis] - min[axis] + 1;
    }
    if (size.x > 64 || size.y > 256 || size.z > 64) throw new Error("选区最大为 64×256×64");
    return { min, max, size, volume: size.x * size.y * size.z };
}
export function end(origin, size) {
    return { x: origin.x + size.x - 1, y: origin.y + size.y - 1, z: origin.z + size.z - 1 };
}
export function deploymentOrigin(block, feetY, house) {
    const offset = house.standingOffset;
    if (offset == null) return block;
    if (!Number.isInteger(offset) || offset < 0 || offset > house.size.y) throw new Error("地基高度超出房屋范围");
    return { x: block.x, y: Math.floor(feetY) - offset, z: block.z };
}
export function* positions(box) {
    for (let x = box.min.x; x <= box.max.x; x++)
        for (let y = box.min.y; y <= box.max.y; y++)
            for (let z = box.min.z; z <= box.max.z; z++) yield { x, y, z };
}
export function outline(box) {
    const points = [];
    for (const axis of ["x", "y", "z"]) {
        const other = ["x", "y", "z"].filter(a => a !== axis);
        for (const a of [box.min[other[0]], box.max[other[0]] + 1])
            for (const b of [box.min[other[1]], box.max[other[1]] + 1]) {
                const steps = Math.min(12, box.size[axis]);
                for (let i = 0; i <= steps; i++) points.push({ [axis]: box.min[axis] + box.size[axis] * i / steps, [other[0]]: a, [other[1]]: b });
            }
    }
    return points;
}
