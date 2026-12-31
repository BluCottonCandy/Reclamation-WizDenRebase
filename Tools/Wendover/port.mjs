import fs from 'node:fs';
import path from 'node:path';
import assert from 'node:assert/strict';

// A deliberately narrow reader for Wendover format 7. Preserve the target's
// original YAML, including tile data and component overrides, without reserializing.
function parse(raw) {
    const text = raw.replace(/\r\n/g, '\n');
    const start = text.indexOf('\nentities:\n');
    const header = text.slice(0, start);
    const count = Number(header.match(/^  entityCount: (\d+)$/m)?.[1]);
    const grid = /^maps:\n- 1\ngrids:\n- ([12])\norphans: \[\]\nnullspace: \[\]$/m.exec(header)?.[1];
    if (start < 0 || !/^  format: 7$/m.test(header) ||
        !grid)
        throw Error('Expected single-grid Wendover format 7 with map 1');

    const groups = new Map(), ids = new Map();
    const body = text.slice(start + 11).replace(/\n\.\.\.\n?$/, '\n');
    for (const block of body.split(/(?=^- proto: )/m)) {
        const match = /^- proto: (""|[\w.-]+)\n  entities:\n/.exec(block);
        if (!match) throw Error('Unexpected prototype group: ' + block.slice(0,70));
        const proto = match[1];
        const rows = groups.get(proto) ?? [];
        groups.set(proto, rows);
        for (const entry of block.slice(match[0].length).split(/(?=^  - uid: )/m)) {
            const id = /^  - uid: (\d+)(?:\n|$)/.exec(entry)?.[1];
            if (!id || ids.has(id)) throw Error('Missing or duplicate UID ' + id);
            ids.set(id, proto);
            rows.push({id, entry: entry.replace(/\n$/, '')});
        }
    }
    if (count !== ids.size || ids.get('1') !== '""' || ids.get(grid) !== '""')
        throw Error('Entity count or root mismatch: ' + count + ' vs ' + ids.size);
    return {groups, ids, count, text, grid};
}

function simple(entry,grid) {
    // No inventory, children, custom state, rotations with unusual units, etc.
    const lines = entry.split('\n');
    if (lines.slice(1,4).join('\n') !== '    components:\n    - type: Transform\n      parent: ' + grid) return false;
    const rest = lines.slice(4);
    const pos = /^      pos: -?\d+(?:\.\d+)?,-?\d+(?:\.\d+)?$/;
    const rot = /^      rot: -?\d+(?:\.\d+)? rad$/;
    return rest.filter(x => pos.test(x)).length === 1 &&
        rest.filter(x => rot.test(x)).length === rest.length - 1 && rest.length <= 2;
}

function plan(source, target, allowed = new Set()) {
    const src = parse(source), dst = parse(target);
    if (src.grid !== dst.grid) throw Error("Map grid mismatch");
    const report = [], blocks = [];
    let added = 0;
    for (const [proto, rows] of src.groups) {
        if (proto === '""') continue;
        const existing = dst.groups.has(proto);
        const stats = {proto, total: rows.length, sameId: 0, conflicts: 0, complex: 0, partial: 0, candidates: 0, staged: 0};
        const batch = [];
        for (const {id, entry} of rows) {
            if (dst.ids.has(id)) {
                if (dst.ids.get(id) === proto) stats.sameId++;
                else stats.conflicts++;
            } else if (!simple(entry,src.grid)) stats.complex++;
            else if (existing) stats.partial++;
            else {
                stats.candidates++;
                if (allowed.has(proto)) batch.push(entry);
            }
        }
        // Avoid splitting groups across runs. Require manual review for mixed groups.
        if (stats.candidates !== rows.length) {
            stats.partial += stats.candidates;
            stats.candidates = 0;
        } else if (batch.length) {
            blocks.push('- proto: ' + proto + '\n  entities:\n' + batch.join('\n'));
            stats.staged = batch.length;
            added += batch.length;
        }
        report.push(stats);
    }
    report.sort((a,b) => b.candidates - a.candidates || a.proto.localeCompare(b.proto));
    if (!added) return {report, added, output: target};
    const output = dst.text.replace(/\n\.\.\.\n?$/, '\n').replace(/\n?$/, '\n')
        .replace(/^  entityCount: \d+$/m, '  entityCount: ' + (dst.count + added)) + blocks.join('\n') + '\n';
    const check = parse(output);
    if (check.count !== dst.count + added) throw Error('Count verification failed');
    for (const [id, proto] of dst.ids)
        if (check.ids.get(id) !== proto) throw Error('Existing entity changed: ' + id);
    return {report, added, output: target.includes('\r\n') ? output.replace(/\n/g, '\r\n') : output};
}

function indexEntities(dir, ids = new Map()) {
    for (const file of fs.readdirSync(dir, {withFileTypes:true})) {
        const name = path.join(dir, file.name);
        if (file.isDirectory()) indexEntities(name, ids);
        if (!file.isFile() || !/\.ya?ml$/i.test(name)) continue;
        const data = fs.readFileSync(name, 'utf8').replace(/^\uFEFF/, '');
        for (const doc of data.split(/(?=^- )/m)) {
            if (!/^- type: entity\s*(?:#.*)?$/m.test(doc) || /^  abstract: true\b/m.test(doc)) continue;
            const id = /^  id: ([\w.-]+)[ \t]*(?:#.*)?\r?$/m.exec(doc)?.[1];
            if (id) ids.set(id, ids.has(id) ? null : name);
        }
    }
    return ids;
}

function selfTest() {
    const base = 'meta:\n  format: 7\n  entityCount: 2\nmaps:\n- 1\ngrids:\n- 2\norphans: []\nnullspace: []\nentities:\n- proto: ""\n  entities:\n  - uid: 1\n  - uid: 2\n';
    const group = (name,id) => '- proto: ' + name + '\n  entities:\n  - uid: ' + id +
        '\n    components:\n    - type: Transform\n      parent: 2\n      rot: 1 rad\n      pos: -1.5,2\n';
    const src = base.replace('Count: 2','Count: 7') + group('A',3) + group('A',4) +
        group('B',5) + '    - type: Storage\n' + group('C',6) + group('D',7) + '...\n';
    const dst = (base.replace('Count: 2','Count: 4') + group('Other',6) + group('D',8)).replaceAll('\n','\r\n');
    const surface = s => s.replaceAll('\r\n','\n').replace('grids:\n- 2','grids:\n- 1').replaceAll('parent: 2','parent: 1');
    assert.equal(plan(surface(src),surface(dst),new Set(['A'])).added,2);
    assert.throws(() => plan(src,surface(dst)));
    const all = new Set(['A','B','C','D']);
    assert.equal(plan(src,dst).output,dst);
    const result = plan(src,dst,all);
    assert.equal(result.added,2);
    assert.equal(parse(result.output).ids.get('6'),'Other');
    assert.equal(plan(src,result.output,all).output,result.output);
    assert.throws(() => parse(src.replace('uid: 4','uid: 3')));
    assert.throws(() => parse(src.replace('Count: 7','Count: 8')));
    assert.throws(() => parse(src.replace('format: 7','format: 8')));
    console.log('Wendover port checks passed');
}

function run([source, out, ...names]) {
    if (source === '--test') return selfTest();
    if (!source || !out) throw Error('Run from rebase root: node Tools/Wendover/port.mjs ORIGINAL NEW_OUTPUT [approved IDs...]');
    const root = 'Resources/Maps/Reclamation';
    const ids = indexEntities('Resources/Prototypes');
    for (const name of names)
        if (!ids.get(name)) throw Error('No unique concrete target prototype found for ' + name);
    const allowed = new Set(names);
    const dest = path.resolve(out);
    for (const repo of [source,'.']) {
        const rel = path.relative(path.resolve(repo),dest);
        if (rel === '' || rel.split(path.sep)[0].toLowerCase() === 'resources')
            throw Error('Choose a new staging directory outside Resources');
    }
    fs.mkdirSync(dest);
    const combined = new Map();
    for (const layer of ['enclave','vault','surface']) {
        const oldName = layer === 'surface' ? 'Wendover-edit.yml' : 'Wendover-' + layer + '-edit.yml';
        const newName = 'Wendover-' + layer + '-terrain.yml';
        const src = fs.readFileSync(path.join(source,root,oldName),'utf8');
        const dst = fs.readFileSync(path.join(root,newName),'utf8');
        const {report, added, output} = plan(src,dst,allowed);
        if (added) {
            assert.equal(plan(src,output,allowed).added,0);
            fs.writeFileSync(path.join(dest,newName),output,{flag:'wx'});
        }
        for (const row of report) {
            if (!combined.has(row.proto)) combined.set(row.proto,{
                proto: row.proto, definition: ids.get(row.proto) || null, candidates: 0, layers: {}
            });
            const item = combined.get(row.proto);
            item.candidates += row.candidates;
            item.layers[layer] = row;
        }
        console.log(layer, added, 'staged');
    }
    const list = [...combined.values()].sort((a,b) => b.candidates - a.candidates);
    const ready = list.filter(x=>x.definition && x.candidates);
    console.table(ready.slice(0,25).map(({proto,candidates})=>({proto,candidates})));
    fs.writeFileSync(path.join(dest,'report.json'),JSON.stringify(list,null,2),{flag:'wx'});
    console.log('Report complete:', ready.length, 'candidate groups with matching definitions');
}

run(process.argv.slice(2));
