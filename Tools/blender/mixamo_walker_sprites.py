"""
Mixamo walker -> Greenly street-walker sprite sheets (v0.45.26).

Renders a rigged Mixamo character into the two sheets the road walkers use (the same front/back pair as the family):
  <id>_front.png  walking towards the viewer, to the lower LEFT of the screen (the game mirrors it for the lower right)
  <id>_back.png   walking away, to the upper LEFT (mirrored for the upper right)
plus <id>_front.json / <id>_back.json describing the grid, the pivot and the clips. Import them in Unity with
Greenly > Art > Import Rendered Walkers... (TownBuilder.EditorTools.RenderedWalkerImporter).

Projection: orthographic, the camera 30 degrees above the ground and 45 degrees round, so the ground is the game's
2:1 diamond (a straight road runs at +/-63.4 degrees from vertical on screen, the same as the road tiles). Transparent
background, no ground shadow, light from the upper left of the screen (fixed to the camera, the same for every view).

Root motion: the walk is rendered from a camera that glides along the walk at the cycle's average speed, so the
planted foot stays on one pixel while the picture's pivot (the ground under the character) moves at the speed written
into the JSON (stridePixelsPerFrame). The game moves the walker at exactly that speed: no sliding, no double movement.

Clips
  walk  one straight, seamless cycle (looped)
  turn  the 180-degree turn (played once, only when a walker turns back at a dead end)
  stop  walk -> standing (0.25 s), from the walk frame in the JSON's stopWalkFrame      } only with --idle <fbx>
  idle  the standing idle, looped (8 fps)                                              } (a Mixamo clip for the same
  start standing -> walk (0.25 s), back into the walk at stopWalkFrame                 }  skeleton, With or Without Skin)

Where the walk comes from
  * --walk <fbx>: a straight Mixamo walk for the same character (In Place on or off). The script finds one full
    cycle (left step + right step) in it automatically.
  * otherwise a STAND-IN cycle is built from the turn clip's only full step (frames 10-24) and its mirror image.
    "Catwalk Walk Turn 180 Tight" has no complete walk cycle of its own (it starts from standing, takes 1.5 steps,
    turns, takes 1.5 steps back and stops), so the stand-in is a placeholder until a real walk is downloaded.

Walk-only characters (v0.45.28, the texting boy C07): without --turn the character (mesh and skeleton) comes from
--walk, and the sheets have no "turn" clip (the game then just walks back at a dead end).

Named activities (v0.45.28): --activity texting names the standing clip "texting" and its transitions "texting_in" /
"texting_out" (the default, idle, keeps "idle" / "stop" / "start"). --idle-seconds N keeps only a seamless loop of at
most N seconds from the start of a long standing clip (the pose that loops back best), so the sheet stays <= 2048 px.

Root-motion clips (v0.45.32, the catwalk boy's turns and dead-end stop):
  --mesh "<fbx>"                the character (mesh and skeleton, e.g. Ty.fbx With Skin); the clips can then all be
                                "Without Skin" downloads for the same skeleton
  --walk-frames A-B             find the walk cycle only in these source frames of --walk; it starts on frame A (the
                                straight lead-in of a Mixamo "Walk Forward Turn" clip is the character's own walk, and
                                its frame 1 is the pose every clip of the set starts on)
  --clip name="<fbx>"           (repeatable) render the whole clip once (12 fps) with its ROOT MOTION: the camera follows
                                the smoothed hips, and the JSON clip carries rootX / rootY, the pivot's screen offset of
                                every frame from the first one (sheet pixels, y up). The game moves the walker by exactly
                                that, so the planted foot stays on one ground point through the turn. Each clip also gets
                                enterWalkFrame (the walk frame its first frame continues) and exitWalkFrame (the walk frame
                                that follows its last frame).
  The catwalk set: turn_left = "Catwalk Walk Forward Turn 90L", turn_right = "...Turn 90R", walk_stop = "Catwalk Walk Stop",
  turn_back = "Catwalk Walk Start Turn 180 Left" (played after walk_stop at a dead end).
  The sheet gets up to 18 columns when 16 would make it taller than 2048 px.

v0.45.33 (the texting boy's turns, C07):
  --clip-blend N                ease over N source frames from the walk into each clip and back, where a clip starts or
                                ends mid-walk (his own walk is Happy Walk, the turns are catwalk clips)
  Sheets with more frames than fit in 2048 px get pages: <id>_<view>.png, <id>_<view>_p2.png ... (JSON "pages",
  "framesPerPage"). A walk cycle of an odd number of frames is resampled to an even one (Happy Walk: 29 -> 30).
  The texting set: --mesh Aj.fbx --walk "Happy Walk.fbx" --idle "Texting While Standing.fbx" --activity texting
  --idle-seconds 12 --clip-blend 6, turn_left / turn_right = "Catwalk Walk Forward Turn 90L/90R", walk_stop =
  "Catwalk Walk Stop Twist L", turn_back = "Catwalk Twist R To Walk 180".

v0.45.34 (the talking couple, C09 + C10, walk-only like the first texting boy, walking as a pair in the game):
  her:  --mesh "C09\\Ch26_nonPBR.fbx" --walk "C09\\Catwalk Walk Forward.fbx" --idle "C09\\Talking.fbx" --activity talking
        --idle-seconds 8 --face 8 --id couple_her
  him:  --mesh "C10\\Ch23_nonPBR.fbx" --walk "C10\\Walking.fbx" --idle "C10\\Breathing Idle.fbx" --activity listening
        --idle-seconds 8 --face 8 --id couple_him
  Each render uses its own temporary folder (<out>/_tmp_<id>), so both can run at the same time.
v0.45.35: --face N (the couple, with --idle-seconds 8): they turn to face each other while talking. Instead of
  <act>_in / <act> / <act>_out the sheets get, for each side (_L = a quarter turn to the walker's own left, _R = right),
  <act>_in_<side> (N frames: the walk turns on the spot while easing into the standing clip), <act>_<side> (the clip,
  turned) and <act>_out_<side> (turning back into the walk). The couple use --face 8.

Run (Blender closed or open, it does not matter; the FBX is only read, never changed):
  blender -b --factory-startup --python mixamo_walker_sprites.py -- [--turn "<turn fbx>"] [--walk "<walk fbx>"]
          [--idle "<idle fbx>"] [--activity idle] [--idle-seconds N] --out "<folder>" [--id catwalk] [--log "<file>"]
          [--mesh "<fbx>"] [--walk-frames A-B] [--clip name="<fbx>" ...]
"""

import json
import math
import os
import sys

import bpy
import numpy as np
from mathutils import Matrix, Vector


# ---------------------------------------------------------------------------------------------------------------- args
def parse_args():
    argv = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []
    opts = {"--id": "catwalk", "--walk": None, "--turn": None, "--idle": None, "--out": None, "--log": None,
            "--activity": "idle", "--idle-seconds": None, "--mesh": None, "--walk-frames": None, "--walk-step": None, "--clip": [],
            "--clip-blend": "0", "--face": None}
    i = 0
    while i < len(argv):
        if argv[i] == "--clip" and i + 1 < len(argv):
            name, _, path = argv[i + 1].partition("=")
            opts["--clip"].append((name.strip(), path.strip().strip('"')))
            i += 2
        elif argv[i] in opts and i + 1 < len(argv):
            opts[argv[i]] = argv[i + 1]
            i += 2
        else:
            i += 1
    if not (opts["--turn"] or opts["--walk"]) or not opts["--out"]:
        raise SystemExit("Pass --turn <fbx> and/or --walk <fbx>, and --out <folder>")
    return opts


OPTS = parse_args()
if OPTS["--log"]:
    fd = os.open(OPTS["--log"], os.O_WRONLY | os.O_CREAT | os.O_TRUNC)
    os.dup2(fd, 1)
    os.dup2(fd, 2)
    sys.stdout = os.fdopen(1, "w", buffering=1)
    sys.stderr = os.fdopen(2, "w", buffering=1)

# ------------------------------------------------------------------------------------------------------------ settings
PX_PER_M = 66.0          # final sheet pixels per metre (the character is ~2.1 m in Mixamo units -> ~120 px tall)
SUPER = 4                # rendered this many times larger, then box-averaged down (clean edges)
CELL_W, CELL_H = 112, 184
PIVOT_X, PIVOT_Y = 56, 24  # the ground point under the character, in cell pixels from the bottom left
COLUMNS = 16             # 16 x 112 = 1792 px wide: the sheets stay under 2048 px (Android limit) with the idle in them
MAX_COLUMNS = 18         # v0.45.32: 18 x 112 = 2016 px, used only when 16 columns would be taller than 2048 px
MAX_ROWS = 2048 // CELL_H  # rows per sheet page (Android's 2048 px limit); more frames go on further pages
ROOT_SMOOTH = 4          # root-motion clips: the camera follows the hips averaged over +/- this many source frames
STEP = 2                 # render every 2nd source frame (24 fps source -> 12 fps sheets)
IDLE_STEP = 3            # the idle barely moves: every 3rd frame (8 fps) keeps the sheet small
BLEND_FRAMES = 3         # walk <-> idle transitions: 3 in-between frames at 12 fps = 0.25 s
ELEVATION = 30.0         # degrees above the ground: 2:1 diamond
OUTLINE_M = 0.018        # dark outline (inverted hull), metres
TURN_FIRST, TURN_LAST = 24, 61       # the 180-degree turn in "Catwalk Walk Turn 180 Tight" (yaw -168 -> 0)
STANDIN_FIRST, STANDIN_LAST = 10, 24  # its only full step (right foot), mirrored for the left


def log(*a):
    print("[walker]", *a)


# ---------------------------------------------------------------------------------------------------------- the scene
def import_fbx(path):
    before = set(bpy.data.objects)
    bpy.ops.import_scene.fbx(filepath=path)
    new = [o for o in bpy.data.objects if o not in before]
    arm = next(o for o in new if o.type == "ARMATURE")
    return arm, new


def setup_scene():
    sc = bpy.context.scene
    try:
        sc.render.engine = "BLENDER_EEVEE_NEXT"
    except TypeError:
        sc.render.engine = "BLENDER_EEVEE"
    sc.render.film_transparent = True
    sc.render.resolution_x = CELL_W * SUPER
    sc.render.resolution_y = CELL_H * SUPER
    sc.render.resolution_percentage = 100
    sc.render.image_settings.file_format = "PNG"
    sc.render.image_settings.color_mode = "RGBA"
    try:
        sc.view_settings.view_transform = "Standard"
    except TypeError:
        pass
    sc.view_settings.look = "None"
    try:
        sc.eevee.taa_render_samples = 32
    except AttributeError:
        pass
    world = bpy.data.worlds.new("GL_World")
    world.use_nodes = True
    bg = next(n for n in world.node_tree.nodes if n.type == "BACKGROUND")
    bg.inputs[0].default_value = (0.92, 0.94, 1.0, 1.0)
    bg.inputs[1].default_value = 1.15
    sc.world = world

    cam_data = bpy.data.cameras.new("GL_Cam")
    cam_data.type = "ORTHO"
    cam_data.ortho_scale = CELL_H / PX_PER_M  # the taller side
    cam_data.sensor_fit = "VERTICAL"
    cam_data.shift_x = (PIVOT_X - CELL_W / 2) / -CELL_H  # pivot pixel -> image centre offset (fraction of the taller side)
    cam_data.shift_y = (CELL_H / 2 - PIVOT_Y) / CELL_H
    cam_data.clip_start = 0.01
    cam_data.clip_end = 100
    cam = bpy.data.objects.new("GL_Cam", cam_data)
    sc.collection.objects.link(cam)
    sc.camera = cam

    sun_data = bpy.data.lights.new("GL_Sun", "SUN")
    sun_data.energy = 2.6
    sun_data.angle = math.radians(25)
    sun = bpy.data.objects.new("GL_Sun", sun_data)
    sc.collection.objects.link(sun)
    return cam, sun


def add_outline(meshes):
    mat = bpy.data.materials.new("GL_Outline")
    mat.use_nodes = True
    nt = mat.node_tree
    for n in list(nt.nodes):
        nt.nodes.remove(n)
    out = nt.nodes.new("ShaderNodeOutputMaterial")
    em = nt.nodes.new("ShaderNodeEmission")
    em.inputs[0].default_value = (0.13, 0.09, 0.07, 1.0)
    nt.links.new(em.outputs[0], out.inputs[0])
    mat.use_backface_culling = True
    for o in meshes:
        if o.type != "MESH":
            continue
        o.data.materials.append(mat)
        mod = o.modifiers.new("GL_Outline", "SOLIDIFY")
        mod.thickness = OUTLINE_M / max(o.matrix_world.to_scale().x, 1e-6)
        mod.offset = 1.0
        mod.use_flip_normals = True
        mod.use_rim = False
        mod.material_offset = len(o.data.materials) - 1  # added last: it thickens the already deformed mesh


def fix_materials():
    """Mixamo materials: texture colour, a little soft, no shine (cartoon look)."""
    for m in bpy.data.materials:
        if not m.use_nodes or m.name.startswith("GL_"):
            continue
        bsdf = next((n for n in m.node_tree.nodes if n.type == "BSDF_PRINCIPLED"), None)
        if bsdf is None:
            continue
        for name, val in (("Roughness", 0.85), ("Metallic", 0.0), ("Specular IOR Level", 0.15)):
            if name in bsdf.inputs:
                try:
                    bsdf.inputs[name].default_value = val
                except TypeError:
                    pass
        # normal maps make the tiny sprite noisy
        for link in list(m.node_tree.links):
            if link.to_node == bsdf and link.to_socket.name == "Normal":
                m.node_tree.links.remove(link)


# -------------------------------------------------------------------------------------------------------- the poses
def pose_bones_in_order(arm):
    out = []

    def walk(b):
        out.append(arm.pose.bones[b.name])
        for c in b.children:
            walk(c)

    for b in arm.data.bones:
        if b.parent is None:
            walk(b)
    return out


def capture(arm, frame):
    """Armature-space matrices of every bone at a source frame."""
    bpy.context.scene.frame_set(frame)
    return {pb.name: pb.matrix.copy() for pb in arm.pose.bones}


def flip_name(n):
    if "Left" in n:
        return n.replace("Left", "Right")
    if "Right" in n:
        return n.replace("Right", "Left")
    return n


def mirrored(arm, pose, forward_arm):
    """The mirror image of a pose (left and right swapped), moved forward by forward_arm (armature space)."""
    S = Matrix.Diagonal((-1.0, 1.0, 1.0, 1.0))  # armature X = world X = the character's left-right
    T = Matrix.Translation(forward_arm)
    res = {}
    for pb in arm.pose.bones:
        src = flip_name(pb.name)
        rest_src = arm.data.bones[src].matrix_local
        delta = pose[src] @ rest_src.inverted()          # rest -> pose, armature space
        res[pb.name] = T @ (S @ delta @ S) @ pb.bone.matrix_local
    return res


def apply_pose(arm, pose, order):
    for pb in order:
        m = pose[pb.name]
        if pb.parent is None:
            basis = pb.bone.matrix_local.inverted() @ m
        else:
            rest_rel = pb.parent.bone.matrix_local.inverted() @ pb.bone.matrix_local
            basis = rest_rel.inverted() @ pose[pb.parent.name].inverted() @ m
        pb.matrix_basis = basis
    bpy.context.view_layer.update()


def blend(order, A, B, t):
    """A pose between A and B (t 0..1): each bone's rotation relative to its parent slerped, so limbs swing, never shrink."""
    out = {}
    for pb in order:
        n = pb.name
        if pb.parent is None:
            ra, rb = A[n], B[n]
        else:
            p = pb.parent.name
            ra, rb = A[p].inverted() @ A[n], B[p].inverted() @ B[n]
        la, qa, sa = ra.decompose()
        lb, qb, sb = rb.decompose()
        if qa.dot(qb) < 0:
            qb.negate()
        m = Matrix.LocRotScale(la.lerp(lb, t), qa.slerp(qb, t), sa.lerp(sb, t))
        out[n] = m if pb.parent is None else out[pb.parent.name] @ m
    return out


def blend_limbs(order, walk, clip, t):
    """v0.45.33: the clip's hips (its root motion and heading) with every limb part-way (t: 0 = walk, 1 = clip) from the
    walk's pose: eases a clip in another walking style into and out of the character's own walk."""
    out = {}
    for pb in order:
        n = pb.name
        if pb.parent is None:
            out[n] = clip[n]
            continue
        p = pb.parent.name
        ra, rb = walk[p].inverted() @ walk[n], clip[p].inverted() @ clip[n]
        la, qa, sa = ra.decompose()
        lb, qb, sb = rb.decompose()
        if qa.dot(qb) < 0:
            qb.negate()
        out[n] = out[p] @ Matrix.LocRotScale(la.lerp(lb, t), qa.slerp(qb, t), sa.lerp(sb, t))
    return out


def shifted(pose, t_arm):
    """The whole pose moved by an armature-space translation."""
    T = Matrix.Translation(t_arm)
    return {k: T @ m for k, m in pose.items()}


def lowest_z(meshes):
    dg = bpy.context.evaluated_depsgraph_get()
    z = 1e9
    for o in meshes:
        e = o.evaluated_get(dg)
        me = e.to_mesh()
        mw = o.matrix_world
        for v in me.vertices:
            z = min(z, (mw @ v.co).z)
        e.to_mesh_clear()
    return z


def smooth(t):
    return t * t * (3 - 2 * t)


def world_point(arm, pose, bone):
    return arm.matrix_world @ pose[bone].to_translation()


def find_bone(arm, suffix):
    return next(b.name for b in arm.pose.bones if b.name.lower().endswith(suffix))


SIG_KEYS = ("leftupleg", "rightupleg", "leftleg", "rightleg", "leftarm", "rightarm", "leftfoot", "rightfoot")


def pose_sig(arm, p):
    """A pose's leg and arm rotations relative to the hips (compares walk phases, whatever the heading)."""
    hips = find_bone(arm, "hips")
    h = p[hips].to_3x3().inverted()
    out = []
    for s in SIG_KEYS:
        q = (h @ p[find_bone(arm, s)].to_3x3()).to_quaternion()
        out.append(np.array(q[:]) * (1 if q.w >= 0 else -1))
    return np.concatenate(out)


def pose_distance(arm, p, q):
    """v0.45.32: how different two walk phases are: 1 - |cos| of each limb's rotation relative to the hips, summed
    (immune to a quaternion's sign, which pose_sig's w >= 0 rule is not when w is near 0)."""
    hp = p[find_bone(arm, "hips")].to_3x3().inverted()
    hq = q[find_bone(arm, "hips")].to_3x3().inverted()
    total = 0.0
    for s in SIG_KEYS + ("spine", "head"):
        b = find_bone(arm, s)
        total += 1.0 - abs((hp @ p[b].to_3x3()).to_quaternion().dot((hq @ q[b].to_3x3()).to_quaternion()))
    return total


def find_cycle(arm, frames, anchor=None):
    """(a, b): one full walk cycle in a straight walk (pose at b ~ pose at a), using leg and arm rotations.
    v0.45.32: with anchor, the cycle starts on that frame (only b is searched)."""
    sig = {f: pose_sig(arm, capture(arm, f)) for f in frames}
    best = None
    lo, hi = frames[0], frames[-1]
    for a in ([anchor] if anchor is not None else frames):
        for b in frames:
            if b - a < 16 or b - a > 48:
                continue
            d = float(np.linalg.norm(sig[a] - sig[b]))
            # prefer cycles away from the clip's start and end (starting and stopping steps)
            d += 0.002 * (max(0, lo + 6 - a) + max(0, b - (hi - 6)))
            if best is None or d < best[0]:
                best = (d, a, b)
    log(f"walk cycle: frames {best[1]}-{best[2]} (difference {best[0]:.3f})")
    return best[1], best[2]


# ------------------------------------------------------------------------------------------------------------ render
def place_camera(cam, sun, target, view_yaw_deg):
    """Ortho camera ELEVATION degrees above the ground, turned view_yaw_deg about Z, looking at target (pivot)."""
    rot = Matrix.Rotation(math.radians(view_yaw_deg), 4, "Z") @ Matrix.Rotation(math.radians(90 - ELEVATION), 4, "X")
    forward = (rot.to_3x3() @ Vector((0, 0, -1))).normalized()
    cam.matrix_world = Matrix.Translation(Vector(target) - forward * 20.0) @ rot
    # light from the upper left of the screen, a little in front of the character
    sun_rot = rot @ Matrix.Rotation(math.radians(-35), 4, "Y") @ Matrix.Rotation(math.radians(-30), 4, "X")
    sun.matrix_world = sun_rot


def render_to_cell(path):
    bpy.context.scene.render.filepath = path
    bpy.ops.render.render(write_still=True)
    img = bpy.data.images.load(path, check_existing=False)
    w, h = img.size
    px = np.array(img.pixels[:], dtype=np.float32).reshape(h, w, 4)
    bpy.data.images.remove(img)
    os.remove(path)
    a = px[..., 3:4]
    pre = np.concatenate([px[..., :3] * a, a], axis=2)
    small = pre.reshape(CELL_H, SUPER, CELL_W, SUPER, 4).mean(axis=(1, 3))
    alpha = small[..., 3:4]
    rgb = np.where(alpha > 1e-4, small[..., :3] / np.maximum(alpha, 1e-4), 0.0)
    cell = np.concatenate([np.clip(rgb, 0, 1), alpha], axis=2)
    edge = max(cell[0, :, 3].max(), cell[-1, :, 3].max(), cell[:, 0, 3].max(), cell[:, -1, 3].max())
    if edge > 0.05:
        log(f"WARNING: {os.path.basename(path)} touches the cell edge (alpha {edge:.2f}): the character is clipped")
    return cell  # rows bottom-up (Blender order)


def sheet_columns(frames):
    """v0.45.32: 16 columns, or up to MAX_COLUMNS when 16 would make the sheet taller than 2048 px."""
    for cols in range(COLUMNS, MAX_COLUMNS + 1):
        if (frames + cols - 1) // cols * CELL_H <= 2048:
            return cols
    return MAX_COLUMNS


def write_pages(cells, out_png):
    """v0.45.33: one sheet, or (more frames than fit in 2048 px) pages of COLUMNS x MAX_ROWS frames:
    <id>_<view>.png, <id>_<view>_p2.png, ... Returns (rows of the first page, columns, frames per page, page paths)."""
    cols = sheet_columns(len(cells))
    if (len(cells) + cols - 1) // cols <= MAX_ROWS:
        rows, cols = write_sheet(cells, out_png)
        return rows, cols, len(cells), [out_png]
    per = COLUMNS * MAX_ROWS
    paths = []
    for k in range(0, len(cells), per):
        path = out_png if k == 0 else out_png[:-4] + f"_p{k // per + 1}.png"
        write_sheet(cells[k:k + per], path, COLUMNS)
        paths.append(path)
    return MAX_ROWS, COLUMNS, per, paths


def write_sheet(cells, out_png, cols=None):
    cols = cols or sheet_columns(len(cells))
    rows = (len(cells) + cols - 1) // cols
    W, H = cols * CELL_W, rows * CELL_H
    if H > 2048:
        log(f"WARNING: {os.path.basename(out_png)} is {H} px tall, over Android's 2048 px: shorten the clip (--idle-seconds)")
    sheet = np.zeros((H, W, 4), dtype=np.float32)
    for i, c in enumerate(cells):
        col, row = i % cols, i // cols
        y0 = H - (row + 1) * CELL_H  # row 0 at the top of the picture (Blender rows run bottom-up)
        sheet[y0:y0 + CELL_H, col * CELL_W:(col + 1) * CELL_W] = c
    img = bpy.data.images.new(os.path.basename(out_png), W, H, alpha=True)
    img.alpha_mode = "STRAIGHT"
    img.pixels = sheet.ravel()
    img.filepath_raw = out_png
    img.file_format = "PNG"
    img.save()
    return rows, cols


def main():
    out = OPTS["--out"]
    os.makedirs(out, exist_ok=True)
    tmp = os.path.join(out, f"_tmp_{OPTS['--id']}")  # v0.45.34: one per walker, so two renders can run at once
    os.makedirs(tmp, exist_ok=True)
    bpy.ops.wm.read_factory_settings(use_empty=True)
    cam, sun = setup_scene()
    has_turn = OPTS["--turn"] is not None
    char_fbx = OPTS["--mesh"] or (OPTS["--turn"] if has_turn else OPTS["--walk"])
    arm, objs = import_fbx(char_fbx)
    meshes = [o for o in objs if o.type == "MESH"]
    fix_materials()
    add_outline(meshes)
    order = pose_bones_in_order(arm)
    hips = find_bone(arm, "hips")
    lfoot, rfoot = find_bone(arm, "leftfoot"), find_bone(arm, "rightfoot")
    turn_action = arm.animation_data.action if has_turn else None
    sc = bpy.context.scene
    sc.render.fps = 24

    # ---- the walk cycle: a list of armature-space poses, one per source frame
    standin = OPTS["--walk"] is None
    step_frames = (STANDIN_FIRST, STANDIN_LAST)
    if OPTS["--walk-step"]:
        # v0.45.32: one straight step of the --walk clip (frames A-B, B the mirror image of A) and its mirror image: a
        # seamless cycle that starts on frame A's pose. The catwalk set's clips have no straight full cycle, but every
        # one starts with the same straight step.
        w0, _, w1 = OPTS["--walk-step"].partition("-")
        step_frames = (int(w0), int(w1))
        warm, wobjs = import_fbx(OPTS["--walk"])
        walk_action = warm.animation_data.action
        for o in wobjs:
            bpy.data.objects.remove(o, do_unlink=True)
        arm.animation_data.action = walk_action
        try:
            arm.animation_data.action_slot = walk_action.slots[0]
        except (AttributeError, IndexError):
            pass
    if standin or OPTS["--walk-step"]:
        first = [capture(arm, f) for f in range(step_frames[0], step_frames[1] + 1)]
        h0 = world_point(arm, first[0], hips)
        h1 = world_point(arm, first[-1], hips)
        step_world = Vector((0.0, h1.y - h0.y, 0.0))  # straight down the road, no sideways drift
        step_arm = arm.matrix_world.inverted().to_3x3() @ step_world
        second = [mirrored(arm, p, step_arm) for p in first[:-1]]
        cycle = first[:-1] + second
        travel = 2 * step_world
        log(f"{'STAND-IN' if standin else 'mirrored-step'} walk: frames {step_frames[0]}-{step_frames[1]} + mirror, {len(cycle)} frames, {travel.length:.3f} m per cycle")
    else:
        if char_fbx != OPTS["--walk"]:  # the walk is another file (with --turn or --mesh): play its action on this character
            warm, wobjs = import_fbx(OPTS["--walk"])
            walk_action = warm.animation_data.action
            for o in wobjs:
                bpy.data.objects.remove(o, do_unlink=True)
            arm.animation_data.action = walk_action
            try:
                arm.animation_data.action_slot = walk_action.slots[0]
            except (AttributeError, IndexError):
                pass
        else:
            walk_action = arm.animation_data.action
        f0, f1 = int(walk_action.frame_range[0]), int(walk_action.frame_range[1])
        anchor = None
        if OPTS["--walk-frames"]:  # v0.45.32: only this part of the clip, starting on its first frame
            w0, _, w1 = OPTS["--walk-frames"].partition("-")
            f0, f1 = max(f0, int(w0)), min(f1, int(w1))
            anchor = f0
        a, b = find_cycle(arm, list(range(f0, f1 + 1)), anchor)
        cycle = [capture(arm, f) for f in range(a, b)]
        end = capture(arm, b)
        travel = world_point(arm, end, hips) - world_point(arm, cycle[0], hips)
        travel.z = 0
        if travel.length < 0.15:  # In Place: the planted foot's backwards speed is the walking speed
            speeds = []
            for p, q in zip(cycle, cycle[1:] + [end]):
                for foot in (lfoot, rfoot):
                    if world_point(arm, p, foot).z < 0.2:
                        d = world_point(arm, q, foot) - world_point(arm, p, foot)
                        speeds.append(-d.y)
            # speeds hold -(planted foot's Y movement): the body moves the opposite way to the planted foot.
            # (v0.45.28: the sign was wrong, the character walked backwards; Mixamo characters face -Y, so v < 0.)
            v = float(np.median(speeds)) if speeds else -0.02
            travel = Vector((0.0, v * len(cycle), 0.0))
            log(f"In Place walk: planted-foot speed {abs(v):.4f} m/frame")
            # v0.45.28: move the in-place poses along the walk, so the gliding camera keeps the character in its cell
            # (and the planted foot stays on one ground point).
            to_arm = arm.matrix_world.inverted().to_3x3()
            cycle = [shifted(p, to_arm @ (travel * (k / len(cycle)))) for k, p in enumerate(cycle)]
            end = shifted(end, to_arm @ travel)
        if has_turn:
            arm.animation_data.action = turn_action
            try:
                arm.animation_data.action_slot = turn_action.slots[0]
            except (AttributeError, IndexError):
                pass

    # The walk must head down -Y (the front camera sees that as the lower left). Turn the views if it doesn't.
    heading = math.degrees(math.atan2(travel.x, travel.y))  # -Y -> 180
    yaw_fix = heading - 180.0
    log(f"walk heading {heading:.1f} deg, {travel.length:.3f} m per {len(cycle)}-frame cycle")

    # ---- the turn (source frames, smoothed hips as the track so it turns on the spot)
    turn = [capture(arm, f) for f in range(TURN_FIRST, TURN_LAST + 1)] if has_turn else []
    turn_hips = [world_point(arm, p, hips) for p in turn]

    arm.animation_data.action = None  # from here on, poses are set by hand
    start_hip = world_point(arm, cycle[0], hips)
    if len(cycle) % STEP:
        # v0.45.33: an odd-length cycle (Happy Walk: 29 frames) is resampled to an even length, so the sheet's every-2nd-frame
        # walk loops seamlessly. The extra poses are blends of their neighbours; the distance per cycle stays the same.
        m = len(cycle) + 1
        ext = cycle + [shifted(cycle[0], arm.matrix_world.inverted().to_3x3() @ travel)]
        res = []
        for k in range(m):
            t = k * len(cycle) / m
            i = int(t)
            res.append(blend(order, ext[i], ext[i + 1], t - i))
        log(f"walk cycle resampled {len(cycle)} -> {m} frames")
        cycle = res
    n = len(cycle)
    px_per_frame = travel.length / n * PX_PER_M * math.hypot(math.cos(math.radians(45)), math.cos(math.radians(45)) * math.sin(math.radians(ELEVATION)))

    def track(i):
        t = start_hip + travel * (i / n)
        t.z = 0.0
        return t

    # ---- the standing idle (v0.45.27): a Mixamo clip "Without Skin" for the same skeleton, played on this character.
    idle = None
    stop_sheet = 0
    if OPTS["--idle"]:
        iarm, iobjs = import_fbx(OPTS["--idle"])
        missing = [b.name for b in arm.data.bones if b.name not in iarm.data.bones]
        if missing:
            raise SystemExit(f"The idle's skeleton is not this character's: missing {missing[:5]}")
        ia = iarm.animation_data.action
        i0, i1 = int(ia.frame_range[0]), int(ia.frame_range[1])
        if OPTS["--idle-seconds"]:
            # A long clip: keep a seamless loop from its start, ending on the pose closest to the first one.
            longest = int(float(OPTS["--idle-seconds"]) * 24)
            hb = find_bone(iarm, "hips")
            keys = [b.name for b in iarm.pose.bones if any(b.name.lower().endswith(k) for k in
                    ("spine2", "neck", "head", "leftarm", "rightarm", "leftforearm", "rightforearm", "lefthand", "righthand"))]

            def sig(p):
                h = p[hb].to_3x3().inverted()
                return np.concatenate([np.array((h @ p[k].to_3x3()).to_quaternion()[:]) *
                                       (1 if (h @ p[k].to_3x3()).to_quaternion().w >= 0 else -1) for k in keys])
            s0 = sig(capture(iarm, i0))
            cands = range(i0 + max(48, longest // 2), min(i1, i0 + longest) + 1)
            i1 = min(cands, key=lambda f: float(np.linalg.norm(sig(capture(iarm, f)) - s0)))
            log(f"{OPTS['--activity']}: loop trimmed to frames {i0}-{i1} ({(i1 - i0) / 24:.1f} s)")
        idle_raw = [capture(iarm, f) for f in range(i0, i1)]  # the last frame repeats the first: left out
        for o in iobjs:
            bpy.data.objects.remove(o, do_unlink=True)
        # Where to stop: the sheet walk frame whose feet are closest together (the swinging foot passing the planted one).
        best = None
        for k, i in enumerate(range(0, n, STEP)):
            d = (world_point(arm, cycle[i], lfoot) - world_point(arm, cycle[i], rfoot)).to_2d().length
            if best is None or d < best[0]:
                best = (d, k, i)
        stop_sheet, stop_i = best[1], best[2]
        # Stand the idle where the walk stops: its feet's midpoint on the walk's ground point, its lowest point on the ground.
        p0 = idle_raw[0]
        mid = (world_point(arm, p0, lfoot) + world_point(arm, p0, rfoot)) * 0.5
        apply_pose(arm, p0, order)
        ground = lowest_z(meshes)
        apply_pose(arm, cycle[stop_i], order)
        walk_ground = lowest_z(meshes)
        delta = track(stop_i) - Vector((mid.x, mid.y, 0.0)) + Vector((0.0, 0.0, walk_ground - ground))
        idle = [shifted(p, arm.matrix_world.inverted().to_3x3() @ delta) for p in idle_raw]
        log(f"idle: {len(idle_raw)} frames ({len(idle_raw) / 24:.1f} s), stops on walk frame {stop_sheet}, "
            f"lifted {walk_ground - ground:+.3f} m to the walk's ground")

    # ---- v0.45.32: root-motion clips ("Without Skin" Mixamo clips for the same skeleton), each played whole
    walk_idx = list(range(0, n, STEP))

    def nearest_walk_frame(pose):
        return int(np.argmin([pose_distance(arm, pose, cycle[i]) for i in walk_idx]))

    root_clips = []
    for cname, cpath in OPTS["--clip"]:
        carm, cobjs = import_fbx(cpath)
        missing = [b.name for b in arm.data.bones if b.name not in carm.data.bones]
        if missing:
            raise SystemExit(f"{cname}: the clip's skeleton is not this character's: missing {missing[:5]}")
        ca = carm.animation_data.action
        c0, c1 = int(ca.frame_range[0]), int(ca.frame_range[1])
        poses = [capture(carm, f) for f in range(c0, c1 + 1)]
        for o in cobjs:
            bpy.data.objects.remove(o, do_unlink=True)
        hips_track = [world_point(arm, p, hips) for p in poses]
        smoothed = []
        for i in range(len(poses)):
            lo, hi = max(0, i - ROOT_SMOOTH), min(len(poses), i + ROOT_SMOOTH + 1)
            c = sum((hips_track[j] for j in range(lo, hi)), Vector()) / (hi - lo)
            c.z = 0.0
            smoothed.append(c)
        h0 = hips_track[0].copy()
        h0.z = 0.0
        # the camera target of each source frame: the first frame's hips, then the smoothed hips' movement from there
        targets = [h0 + (c - smoothed[0]) for c in smoothed]
        sheet_idx = list(range(0, len(poses), STEP))
        enter = nearest_walk_frame(poses[0])
        exit_ = (nearest_walk_frame(poses[sheet_idx[-1]]) + 1) % len(walk_idx)
        move = targets[sheet_idx[-1]] - targets[0]
        log(f"{cname}: frames {c0}-{c1} ({len(sheet_idx)} sheet frames), moves ({move.x:+.2f}, {move.y:+.2f}) m, "
            f"enters on walk frame {enter}, walk frame {exit_} follows")
        nblend = int(OPTS["--clip-blend"])
        if nblend > 0:
            # v0.45.33: ease from the walk into the clip, and from the clip back into the walk, over nblend source frames,
            # where the clip starts or ends mid-walk (another character's walking style: the catwalk turns on the Happy Walk).
            last = sheet_idx[-1]
            if pose_distance(arm, poses[0], cycle[enter * STEP]) < 0.2:
                for k in range(min(nblend, last + 1)):
                    w = cycle[(enter * STEP + k) % n]
                    poses[k] = blend_limbs(order, w, poses[k], smooth((k + 1) / (nblend + 1)))
            if pose_distance(arm, poses[last], cycle[(exit_ * STEP - STEP) % n]) < 0.2:
                for k in range(nblend):
                    i = last - k
                    w = cycle[(exit_ * STEP - STEP - k) % n]
                    poses[i] = blend_limbs(order, w, poses[i], smooth((k + 1) / (nblend + 1)))
        root_clips.append((cname, poses, targets, sheet_idx, enter, exit_))

    for view, base_yaw in (("front", 45.0), ("back", 135.0)):
        cells, clips = [], []
        # walk
        idx = list(range(0, n, STEP))
        for k, i in enumerate(idx):
            apply_pose(arm, cycle[i], order)
            target = start_hip + travel * (i / n)
            target.z = 0.0
            place_camera(cam, sun, target, base_yaw + yaw_fix)
            cells.append(render_to_cell(os.path.join(tmp, f"{view}_walk_{k:02d}.png")))
        clips.append({"name": "walk", "first": 0, "count": len(idx), "loop": True})
        # turn
        t0 = len(cells)
        for k, i in enumerate(range(0, len(turn), STEP)):  # (none for a walk-only character)
            apply_pose(arm, turn[i], order)
            lo, hi = max(0, i - 4), min(len(turn), i + 5)
            c = sum((turn_hips[j] for j in range(lo, hi)), Vector()) / (hi - lo)
            c.z = 0.0
            place_camera(cam, sun, c, base_yaw)
            cells.append(render_to_cell(os.path.join(tmp, f"{view}_turn_{k:02d}.png")))
        if turn:
            clips.append({"name": "turn", "first": t0, "count": len(cells) - t0, "loop": False})
        if idle is not None and OPTS["--face"]:
            # v0.45.35: the activity done facing someone beside them (the talking couple): for each side, the walk turns on the
            # spot 90 degrees to the walker's own left ("_L") or right ("_R") while it eases into the standing clip, the clip
            # plays turned, then they turn back into the walk. Clips <act>_in_L, <act>_L, <act>_out_L and the same with _R.
            act = OPTS["--activity"]
            nturn = int(OPTS["--face"])
            here = track(stop_i)
            place_camera(cam, sun, here, base_yaw + yaw_fix)
            m_arm = arm.matrix_world
            for side, yaw in (("L", 90.0), ("R", -90.0)):
                def turned(pose, deg):
                    w = Matrix.Translation(here) @ Matrix.Rotation(math.radians(deg), 4, "Z") @ Matrix.Translation(-here)
                    a = m_arm.inverted() @ w @ m_arm
                    return {k: a @ m for k, m in pose.items()}
                s0 = len(cells)
                for k in range(nturn):
                    t = smooth((k + 1) / (nturn + 1))
                    apply_pose(arm, turned(blend(order, cycle[stop_i], idle[0], t), yaw * t), order)
                    cells.append(render_to_cell(os.path.join(tmp, f"{view}_{side}_in_{k:02d}.png")))
                clips.append({"name": f"{act}_in_{side}", "first": s0, "count": len(cells) - s0, "loop": False})
                s0 = len(cells)
                for k, i in enumerate(range(0, len(idle), IDLE_STEP)):
                    apply_pose(arm, turned(idle[i], yaw), order)
                    cells.append(render_to_cell(os.path.join(tmp, f"{view}_{side}_idle_{k:02d}.png")))
                clips.append({"name": f"{act}_{side}", "first": s0, "count": len(cells) - s0, "loop": True})
                s0 = len(cells)
                for k in range(nturn):
                    t = smooth((k + 1) / (nturn + 1))
                    apply_pose(arm, turned(blend(order, idle[0], cycle[stop_i], t), yaw * (1 - t)), order)
                    cells.append(render_to_cell(os.path.join(tmp, f"{view}_{side}_out_{k:02d}.png")))
                clips.append({"name": f"{act}_out_{side}", "first": s0, "count": len(cells) - s0, "loop": False})
        elif idle is not None:
            act = OPTS["--activity"]
            loop_name = act
            enter_name, exit_name = ("stop", "start") if act == "idle" else (f"{act}_in", f"{act}_out")
            # stop: walk frame -> idle, in place (the game stops moving on the stop frame)
            here = track(stop_i)
            place_camera(cam, sun, here, base_yaw + yaw_fix)
            s0 = len(cells)
            for k in range(BLEND_FRAMES):
                apply_pose(arm, blend(order, cycle[stop_i], idle[0], smooth((k + 1) / (BLEND_FRAMES + 1))), order)
                cells.append(render_to_cell(os.path.join(tmp, f"{view}_stop_{k:02d}.png")))
            clips.append({"name": enter_name, "first": s0, "count": len(cells) - s0, "loop": False})
            s0 = len(cells)
            for k, i in enumerate(range(0, len(idle), IDLE_STEP)):
                apply_pose(arm, idle[i], order)
                cells.append(render_to_cell(os.path.join(tmp, f"{view}_idle_{k:02d}.png")))
            clips.append({"name": loop_name, "first": s0, "count": len(cells) - s0, "loop": True})
            s0 = len(cells)
            for k in range(BLEND_FRAMES):
                apply_pose(arm, blend(order, idle[0], cycle[stop_i], smooth((k + 1) / (BLEND_FRAMES + 1))), order)
                cells.append(render_to_cell(os.path.join(tmp, f"{view}_start_{k:02d}.png")))
            clips.append({"name": exit_name, "first": s0, "count": len(cells) - s0, "loop": False})
        # v0.45.32: root-motion clips. rootX / rootY: the pivot's screen offset from the first frame, sheet pixels, y up.
        for cname, poses, targets, sheet_idx, enter, exit_ in root_clips:
            s0 = len(cells)
            rx, ry = [], []
            for k, i in enumerate(sheet_idx):
                apply_pose(arm, poses[i], order)
                place_camera(cam, sun, targets[i], base_yaw + yaw_fix)
                m3 = cam.matrix_world.to_3x3()
                d = targets[i] - targets[0]
                rx.append(round(d.dot(m3 @ Vector((1.0, 0.0, 0.0))) * PX_PER_M, 3))
                ry.append(round(d.dot(m3 @ Vector((0.0, 1.0, 0.0))) * PX_PER_M, 3))
                cells.append(render_to_cell(os.path.join(tmp, f"{view}_{cname}_{k:02d}.png")))
            clips.append({"name": cname, "first": s0, "count": len(cells) - s0, "loop": False,
                          "rootX": rx, "rootY": ry, "enterWalkFrame": enter, "exitWalkFrame": exit_})

        png = os.path.join(out, f"{OPTS['--id']}_{view}.png")
        rows, cols, per_page, pages = write_pages(cells, png)
        meta = {
            "id": f"{OPTS['--id']}_{view}",
            "cellWidth": CELL_W, "cellHeight": CELL_H, "columns": cols, "rows": rows, "frames": len(cells),
            "pages": len(pages), "framesPerPage": per_page,
            "pivotX": PIVOT_X, "pivotY": PIVOT_Y, "pixelsPerMetre": PX_PER_M,
            "framesPerSecond": 24.0 / STEP,
            "stridePixelsPerFrame": px_per_frame * STEP,
            "facesLeft": True,
            "standIn": standin,
            "stopWalkFrame": stop_sheet if idle is not None else -1,
            "idleFramesPerSecond": 24.0 / IDLE_STEP,
            "clips": clips,
        }
        with open(os.path.join(out, f"{OPTS['--id']}_{view}.json"), "w") as f:
            json.dump(meta, f, indent=2)
        log(f"{view}: {len(cells)} frames -> {', '.join(pages)}")

    log(f"stride {px_per_frame * STEP:.3f} px per sheet frame at {24.0 / STEP:.0f} fps")
    try:
        os.rmdir(tmp)
    except OSError:
        pass


try:
    main()
    log("done")
except Exception:
    import traceback
    traceback.print_exc()
sys.stdout.flush()
sys.stderr.flush()
os._exit(0)
