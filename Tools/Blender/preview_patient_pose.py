"""
Preview of HumanPatientPose (Assets/HSE/Scripts/Training/HumanPatientPose.cs) in Blender: lays a Mixamo T-pose
character on the hospital bed with the same numbers the Unity component uses, and renders a picture, so the
pose can be checked without the headset.
Run: blender --background --factory-startup --python Tools/Blender/preview_patient_pose.py -- <project> <Model.fbx> <out.png>

Frames: Unity bed space (x, y, z) = Blender bed space (x, z, y); a rotation angle about the same axis flips sign.
"""
import math
import os
import sys

import bpy
from mathutils import Matrix, Quaternion, Vector

argv = sys.argv[sys.argv.index("--") + 1:]
project, fbx, out = argv[0], argv[1], argv[2]
OVR = dict(a.split("=") for a in argv[3:])  # e.g. hips=0,0.66,0.0 lift=28 tilt=-2

# Same defaults as HumanPatientPose / PatientRoomBuilder (Unity bed space).
HIPS_U = Vector((0, 0.69, 0.12))
TORSO_LIFT, LEG_TILT, LEG_SPREAD, HEAD_PITCH = 26.0, -3.5, 4.0, 14.0
ELBOW_R_U, WRIST_R_U = Vector((-0.25, 0.66, 0.305)), Vector((-0.3, 0.635, 0.06))
ELBOW_L_U, WRIST_L_U = Vector((0.25, 0.66, 0.305)), Vector((0.3, 0.635, 0.06))
HEIGHT = 1.72
if "hips" in OVR: HIPS_U = Vector(tuple(float(x) for x in OVR["hips"].split(",")))
TORSO_LIFT = float(OVR.get("lift", TORSO_LIFT)); LEG_TILT = float(OVR.get("tilt", LEG_TILT)); HEAD_PITCH = float(OVR.get("pitch", HEAD_PITCH))


def U(v):  # Unity bed point -> Blender
    return Vector((v.x, v.z, v.y))


bpy.ops.wm.open_mainfile(filepath=os.path.join(project, "Tools", "Blender", "HospitalBed.blend"))
for ob in list(bpy.context.scene.objects):
    if ob.type in {"CAMERA", "LIGHT"}:
        bpy.data.objects.remove(ob)
before = set(bpy.context.scene.objects)
bpy.ops.import_scene.fbx(filepath=fbx)
new = [o for o in bpy.context.scene.objects if o not in before]
arm = next(o for o in new if o.type == "ARMATURE")
arm.animation_data_clear()  # the FBX carries a one-frame T-pose action that would override the pose at render time
meshes = [o for o in new if o.type == "MESH"]
for o in new:
    n = o.name.lower()
    if any(k in n for k in ("shoe", "sneaker", "eyelash")):
        o.hide_render = True
bpy.context.view_layer.update()

# Height, then lie on the back: model up -> headboard (+Y), face (-Y in Blender) -> ceiling.
zs = [(o.matrix_world @ Vector(c)).z for o in meshes for c in o.bound_box]
h = max(zs) - min(zs)
arm.scale = arm.scale * (HEIGHT / h)
arm.rotation_mode = "QUATERNION"
arm.rotation_quaternion = Quaternion((1, 0, 0), math.radians(-90)) @ arm.rotation_euler.to_quaternion()
bpy.context.view_layer.update()


def bone(name):
    for pb in arm.pose.bones:
        if pb.name.split(":")[-1] == name:
            return pb
    return None


def world(pb):
    return arm.matrix_world @ pb.matrix


def head_pos(pb):
    return world(pb).to_translation()


def rotate(pb, axis, degrees_unity):
    """World rotation about the bone's head; angle given as in Unity (sign flipped for Blender)."""
    if not pb:
        return
    q = Quaternion(Vector(axis).normalized(), math.radians(-degrees_unity))
    p = head_pos(pb)
    m = Matrix.Translation(p) @ q.to_matrix().to_4x4() @ Matrix.Translation(-p) @ world(pb)
    pb.matrix = arm.matrix_world.inverted() @ m
    bpy.context.view_layer.update()


def aim(pb, child, target):
    if not pb or not child:
        return
    a, b = head_pos(child) - head_pos(pb), target - head_pos(pb)
    q = a.rotation_difference(b)
    p = head_pos(pb)
    m = Matrix.Translation(p) @ q.to_matrix().to_4x4() @ Matrix.Translation(-p) @ world(pb)
    pb.matrix = arm.matrix_world.inverted() @ m
    bpy.context.view_layer.update()


hips = bone("Hips")
arm.location += U(HIPS_U) - head_pos(hips)
bpy.context.view_layer.update()

right = (1, 0, 0)
rotate(bone("Spine"), right, -TORSO_LIFT * 0.25)
rotate(bone("Spine1"), right, -TORSO_LIFT * 0.4)
rotate(bone("Spine2"), right, -TORSO_LIFT * 0.35)
rotate(bone("Neck"), right, HEAD_PITCH)
rotate(bone("RightUpLeg"), right, -LEG_TILT)
rotate(bone("LeftUpLeg"), right, -LEG_TILT)
rotate(bone("RightUpLeg"), (0, 0, 1), LEG_SPREAD)
rotate(bone("LeftUpLeg"), (0, 0, 1), -LEG_SPREAD)
aim(bone("RightArm"), bone("RightForeArm"), U(ELBOW_R_U))
aim(bone("RightForeArm"), bone("RightHand"), U(WRIST_R_U))
aim(bone("LeftArm"), bone("LeftForeArm"), U(ELBOW_L_U))
aim(bone("LeftForeArm"), bone("LeftHand"), U(WRIST_L_U))

# Markers for the interaction points (wristband, puncture site).
for name, p in (("Wrist_R", WRIST_R_U), ("Elbow_R", ELBOW_R_U)):
    bpy.ops.mesh.primitive_uv_sphere_add(radius=0.012, location=U(p))
    bpy.context.active_object.name = "Marker_" + name

scene = bpy.context.scene
world_ = bpy.data.worlds.new("W")
world_.use_nodes = True
world_.node_tree.nodes["Background"].inputs["Color"].default_value = (0.8, 0.82, 0.85, 1)
scene.world = world_
for loc, e in (((2, -2, 3), 600), ((-2.5, 1, 2.5), 300)):
    ld = bpy.data.lights.new("L", "AREA")
    ld.energy = e
    ld.size = 2
    lo = bpy.data.objects.new("L", ld)
    lo.location = loc
    lo.rotation_euler = (Vector((0, 0, 0.6)) - Vector(loc)).to_track_quat("-Z", "Y").to_euler()
    scene.collection.objects.link(lo)
views = (("side", (-2.6, 0.1, 1.0)), ("top", (0.0, 0.05, 3.2)), ("nurse", (-1.3, -0.6, 1.6)))
scene.render.engine = "BLENDER_EEVEE_NEXT"
scene.view_settings.view_transform = "Standard"
scene.render.resolution_x = 900
scene.render.resolution_y = 600
for label, loc in views:
    cd = bpy.data.cameras.new("Cam")
    cd.lens = 32
    cam = bpy.data.objects.new("Cam", cd)
    scene.collection.objects.link(cam)
    cam.location = loc
    cam.rotation_euler = (Vector((0, 0.1, 0.7)) - Vector(loc)).to_track_quat("-Z", "Y").to_euler()
    scene.camera = cam
    scene.render.filepath = out.replace(".png", "_" + label + ".png")
    bpy.ops.render.render(write_still=True)
    print("[HSE] preview", scene.render.filepath)
