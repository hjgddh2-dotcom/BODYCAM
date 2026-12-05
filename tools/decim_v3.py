# Blender: decimate skinned meshes of an FBX, export, re-import and verify. Usage: blender -b --python-exit-code 1 --python decim_v1.py -- in.fbx out.fbx ratio
import bpy, sys, os

a = sys.argv[sys.argv.index('--') + 1:]
src, dst, ratio = a[0], a[1], float(a[2])
ov = dict((x.split('=')[0], float(x.split('=')[1])) for x in a[3:])   # per-mesh ratio, e.g. Gloves=0.7 (1 = keep as is)
rep = []


def log(s):
    print(s)
    rep.append(s)


def tris(o):
    return sum(len(p.vertices) - 2 for p in o.data.polygons)


def snap():
    ms = [o for o in bpy.data.objects if o.type == 'MESH']
    bones = set()
    for o in bpy.data.objects:
        if o.type == 'ARMATURE':
            bones |= set(b.name for b in o.data.bones)
    info = dict((o.name, (tris(o), tuple(round(x, 3) for x in o.dimensions))) for o in ms)
    return ms, bones, info


def fresh_import(path):
    bpy.ops.wm.read_factory_settings(use_empty=True)
    try:
        bpy.ops.import_scene.fbx(filepath=path, use_anim=False)
    except TypeError:
        bpy.ops.import_scene.fbx(filepath=path)
    return snap()


ms, bones0, info0 = fresh_import(src)
log('SRC %s meshes=%d bones=%d tris=%d' % (os.path.basename(src), len(ms), len(bones0), sum(v[0] for v in info0.values())))
for o in ms:
    r = ov.get(o.name, ratio)
    if r >= 0.999:
        log('KEEP ' + o.name)
        continue
    if o.data.shape_keys:
        log('SKIP shape keys: ' + o.name)
        continue
    if o.data.users > 1:
        o.data = o.data.copy()
    m = o.modifiers.new('Dec', 'DECIMATE')
    m.decimate_type = 'COLLAPSE'
    m.ratio = r
    m.use_collapse_triangulate = True
    m.delimit = {'MATERIAL'}
    with bpy.context.temp_override(object=o, active_object=o, selected_objects=[o]):
        bpy.ops.object.modifier_move_to_index(modifier=m.name, index=0)
        bpy.ops.object.modifier_apply(modifier=m.name)

os.makedirs(os.path.dirname(os.path.abspath(dst)), exist_ok=True)
bpy.ops.export_scene.fbx(filepath=dst, object_types={'ARMATURE', 'MESH', 'EMPTY'}, add_leaf_bones=False, bake_anim=False, use_selection=False)

ms1, bones1, info1 = fresh_import(dst)
log('DST %s meshes=%d bones=%d tris=%d' % (os.path.basename(dst), len(ms1), len(bones1), sum(v[0] for v in info1.values())))
bad = []
if bones0 != bones1:
    bad.append('BONES differ: -%s +%s' % (sorted(bones0 - bones1)[:5], sorted(bones1 - bones0)[:5]))
if set(info0) != set(info1):
    bad.append('MESH NAMES differ: -%s +%s' % (sorted(set(info0) - set(info1)), sorted(set(info1) - set(info0))))
for n in sorted(info0):
    if n not in info1:
        continue
    t0, d0 = info0[n]
    t1, d1 = info1[n]
    log('%-34s tris %6d -> %6d   dim %s -> %s' % (n[:34], t0, t1, d0, d1))
    for x, y in zip(d0, d1):
        if abs(x - y) > 0.02 * max(abs(x), 0.01):
            bad.append('DIM changed: ' + n)
            break
log('VERDICT: ' + ('OK' if not bad else 'CHECK'))
for b in bad:
    log(' - ' + b)
open(os.path.join(os.path.dirname(os.path.abspath(dst)), 'report.txt'), 'w').write('\n'.join(rep) + '\n')
