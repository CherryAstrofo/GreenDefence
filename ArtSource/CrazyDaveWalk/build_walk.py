"""
Build a 24-frame walk cycle for Crazy Dave (rigged PvZ GW2 FBX) and save a .blend + previews.

Coordinate facts measured from the imported rig:
  - character faces -Y, left side is +X, up is +Z (world space)
  - rest pose is an A-pose; arms point ~43 deg down-outward
  - Hips (pelvis) is at z ~ 0.90, feet at z ~ 0.0 (world units)
"""
import bpy, os, math, sys
from mathutils import Vector, Matrix, Quaternion

FBX = r"D:\Unity Project\CS423_Project\Assets\Model\crazy-dave-pvz-garden-warfare-2\source\crazydave_body_crazydave_Mesh.fbx"
WORK = r"D:\Tools\Blender\work"
OUT = os.path.join(WORK, "preview")
BLEND_OUT = os.path.join(WORK, "crazydave_walk.blend")
os.makedirs(OUT, exist_ok=True)

FPS = 24
CYCLE = 24          # frames for one full cycle (two steps) -> 1.0 s
KEY_STEP = 3        # one key pose every 3 frames -> 8 poses per cycle

bpy.ops.wm.read_factory_settings(use_empty=True)
bpy.ops.import_scene.fbx(filepath=FBX)
scene = bpy.context.scene
scene.render.fps = FPS
scene.frame_start = 1
scene.frame_end = 1 + CYCLE

arm = [o for o in bpy.data.objects if o.type == 'ARMATURE'][0]
mw = arm.matrix_world.copy()

def wpos(bone_name):
    return mw @ arm.data.bones[bone_name].head_local

def rest_q(bone_name):
    return (mw @ arm.data.bones[bone_name].matrix_local).to_quaternion().normalized()

# ---------------------------------------------------------------- pose library
# All limb angles below are "swing degrees": positive swings the limb tip FORWARD (-Y).
def sw(deg):
    return Matrix.Rotation(math.radians(-deg), 3, 'X')

def rz(deg):
    return Matrix.Rotation(math.radians(deg), 3, 'Z')

def rx(deg):
    return Matrix.Rotation(math.radians(deg), 3, 'X')

# --- arm lowering (A-pose -> hanging arms with a little outward clearance) ---
def lower_arm(side, outward_deg=20.0):
    b = side + "Arm"
    f = side + "ForeArm"
    d0 = (wpos(f) - wpos(b)).normalized()
    sign = 1.0 if side == "Left" else -1.0
    phi = math.radians(outward_deg)
    target = Vector((sign * math.sin(phi), 0.0, -math.cos(phi)))
    return d0.rotation_difference(target).to_matrix()

LOWER = {"Left": lower_arm("Left"), "Right": lower_arm("Right")}

# --- leg tables over the 8 key phases; left leg listed, right leg = shifted by 4 ---
# phase: 0 contact-L, 1 down-L, 2 passing-L, 3 up-L, 4 contact-R, 5 down-R, 6 passing-R, 7 up-R
THIGH = [30.0, 20.0, 2.0, -16.0, -24.0, -34.0, 10.0, 34.0]   # hip swing, + = leg forward
KNEE  = [6.0, 26.0, 6.0, 10.0, 18.0, 42.0, 62.0, 34.0]      # knee flexion, + = bend
FOOTW = [12.0, 0.0, 0.0, -12.0, -28.0, -42.0, -8.0, 4.0]    # absolute foot pitch, + = toe up (0 = flat)
# arm swing of the LEFT arm; right arm uses shifted index (arms oppose legs)
ARMSW = [-20.0, -14.0, 0.0, 15.0, 24.0, 15.0, 0.0, -13.0]
ELBOW = [8.0, 10.0, 16.0, 24.0, 28.0, 24.0, 16.0, 10.0]

def build_pose(p):
    """Return {bone_name: ('rot', Quaternion delta in world) , 'Hips_loc': Vector delta} for phase p."""
    idxL = p % 8
    idxR = (p + 4) % 8
    phi = 2.0 * math.pi * p / 8.0
    c1 = math.cos(phi)          # +1 at p0 (left leg forward)
    s1 = math.sin(phi)

    pose = {}

    # ---------------- pelvis ----------------
    yaw_pelvis = -6.0 * c1       # left hip leads when the left leg is forward
    pitch_pelvis = 3.0           # slight forward lean of the whole body
    pose["Hips"] = (rz(yaw_pelvis) @ rx(pitch_pelvis)).to_quaternion()
    bob = -0.010 - 0.028 * math.cos(2.0 * (phi - math.pi / 4.0) * 2.0 / 2.0)  # placeholder, replaced below
    bob = -0.010 - 0.028 * math.cos(2.0 * (phi - math.pi / 4.0))             # 2 bobs per cycle, lowest at p1/p5
    sway_x = 0.020 * s1                                                      # shift over the supporting foot
    pose["Hips_loc"] = Vector((sway_x, 0.0, bob))

    # ---------------- spine (counter-rotation + hunch) ----------------
    pose["Spine"]  = (rz(2.5 * c1) @ rx(2.0)).to_quaternion()
    pose["Spine1"] = (rz(2.5 * c1) @ rx(3.0)).to_quaternion()
    pose["Spine2"] = (rz(2.0 * c1) @ rx(2.0)).to_quaternion()
    pose["Neck"]   = (rz(-3.5 * c1) @ rx(-4.0)).to_quaternion()

    # ---------------- legs ----------------
    for side, idx in (("Left", idxL), ("Right", idxR)):
        th = THIGH[idx]
        kn = KNEE[idx]
        fw = FOOTW[idx]
        foot_local = fw - th + kn   # world pitch = thigh - knee + foot_local
        pose[side + "UpLeg"] = sw(th).to_quaternion()
        pose[side + "Leg"]   = sw(-kn).to_quaternion()
        pose[side + "Foot"]  = sw(foot_local).to_quaternion()

    # ---------------- arms ----------------
    for side, idx in (("Left", idxL), ("Right", idxR)):
        swing = ARMSW[idx]
        flex = ELBOW[idx]
        du = sw(swing) @ LOWER[side]
        pose[side + "Arm"]     = du.to_quaternion()
        pose[side + "ForeArm"] = sw(flex).to_quaternion()

    return pose

# ---------------------------------------------------------------- apply + keyframe
ANIM_BONES = ["Hips", "Spine", "Spine1", "Spine2", "Neck",
              "LeftUpLeg", "LeftLeg", "LeftFoot", "RightUpLeg", "RightLeg", "RightFoot",
              "LeftArm", "LeftForeArm", "RightArm", "RightForeArm"]

rest = {b: rest_q(b) for b in ANIM_BONES}
rest_inv = {b: q.inverted() for b, q in rest.items()}

for pb in arm.pose.bones:
    pb.rotation_mode = 'QUATERNION'

arm.animation_data_create()
action = bpy.data.actions.new("Walk")
action.use_fake_user = True
arm.animation_data.action = action

prev_q = {}
pose_cache = {}

# key two extra cycles on both sides so Bezier handles at frame 1 / 25 see real neighbours
first_frame = 1 - CYCLE
last_frame = 1 + 2 * CYCLE
for f in range(first_frame, last_frame + 1, KEY_STEP):
    p = ((f - 1) // KEY_STEP) % 8
    pose = pose_cache.setdefault(p, build_pose(p))
    for b in ANIM_BONES:
        pb = arm.pose.bones[b]
        q = rest_inv[b] @ pose[b] @ rest[b]
        if b in prev_q and prev_q[b].dot(q) < 0.0:
            q = -q
        prev_q[b] = q.copy()
        pb.rotation_quaternion = q
        pb.keyframe_insert(data_path="rotation_quaternion", frame=f, group=b)
    # pelvis translation
    pb = arm.pose.bones["Hips"]
    pb.location = rest_inv["Hips"] @ pose["Hips_loc"]
    pb.keyframe_insert(data_path="location", frame=f, group="Hips")

# smooth Bezier handles
def get_fcurves(act):
    fc = []
    try:
        fc = list(act.fcurves)
    except Exception:
        pass
    if not fc:
        for layer in act.layers:
            for strip in layer.strips:
                for bag in strip.channelbags:
                    fc.extend(bag.fcurves)
    return fc

fcurves = get_fcurves(action)
print("FCURVES:", len(fcurves), "frame range:", action.frame_range[:])
for fcu in fcurves:
    for kp in fcu.keyframe_points:
        kp.interpolation = 'BEZIER'
        kp.handle_left_type = 'AUTO_CLAMPED'
        kp.handle_right_type = 'AUTO_CLAMPED'
    fcu.update()
# keep only the exported window visible; extra keys live outside 1..25 on purpose
print("ACTION:", action.name, "slots:", [s.name_display for s in getattr(action, "slots", [])])

# ---------------------------------------------------------------- render previews
engine = 'BLENDER_EEVEE'
scene.render.engine = engine
scene.render.resolution_x = 360
scene.render.resolution_y = 480
scene.render.image_settings.file_format = 'PNG'
scene.view_settings.view_transform = 'Standard'
scene.render.film_transparent = False

world = bpy.data.worlds.new("W")
scene.world = world
world.use_nodes = True
bg = world.node_tree.nodes.get("Background")
if bg:
    bg.inputs[0].default_value = (0.86, 0.86, 0.90, 1.0)
    bg.inputs[1].default_value = 1.0

light_data = bpy.data.lights.new("Sun", type='SUN')
light_data.energy = 3.5
light = bpy.data.objects.new("Sun", light_data)
scene.collection.objects.link(light)
light.rotation_euler = (math.radians(55), math.radians(10), math.radians(-35))

cam_data = bpy.data.cameras.new("Cam")
cam_data.type = 'ORTHO'
cam_data.ortho_scale = 2.85
cam = bpy.data.objects.new("Cam", cam_data)
scene.collection.objects.link(cam)
scene.camera = cam
TARGET = Vector((0.0, -0.05, 1.12))

def look_at(obj, target):
    d = target - obj.location
    obj.rotation_euler = d.to_track_quat('-Z', 'Y').to_euler()

VIEWS = {
    "side": Vector((6.0, -0.3, 0.25)),
    "front": Vector((-2.6, -5.6, 0.25)),
}

# ground plane for foot-contact readability
bpy.ops.mesh.primitive_plane_add(size=6.0, location=(0, 0, 0.0))
ground = bpy.context.active_object
gm = bpy.data.materials.new("Ground")
gm.use_nodes = True
gm.node_tree.nodes["Principled BSDF"].inputs["Base Color"].default_value = (0.72, 0.72, 0.74, 1)
gm.node_tree.nodes["Principled BSDF"].inputs["Roughness"].default_value = 0.9
ground.data.materials.append(gm)

for vname, offset in VIEWS.items():
    cam.location = TARGET + offset
    look_at(cam, TARGET)
    for p in range(8):
        f = 1 + p * KEY_STEP
        scene.frame_set(f)
        scene.render.filepath = os.path.join(OUT, f"walk_{vname}_p{p}.png")
        bpy.ops.render.render(write_still=True)
        print("rendered", scene.render.filepath)

# save working .blend (without ground/camera clutter removed? keep camera+light for re-render convenience)
bpy.ops.wm.save_as_mainfile(filepath=BLEND_OUT)
print("SAVED", BLEND_OUT)