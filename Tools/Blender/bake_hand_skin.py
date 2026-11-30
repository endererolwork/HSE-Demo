"""
Bakes a realistic skin texture set for the XR Hands sample hand mesh (its own UVs, map1):
  HandSkin_Albedo.png  - natural skin tone with subtle mottling
  HandSkin_Normal.png  - fine pores and skin grain (OpenGL tangent space, as Unity expects)
The sample's UV layout puts palm and back of the hand on the same texels, so the bake keeps to an even,
direction-free skin look (no regional tints).
Run: blender --background --factory-startup --python Tools/Blender/bake_hand_skin.py -- <project_root>
Output: Assets/HSE/Textures/Hands/
"""
import os
import sys

import bpy
from mathutils import Vector

argv = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []
project = argv[0] if argv else os.getcwd()
src = os.path.join(project, "Assets", "Samples", "XR Hands", "1.8.1", "HandVisualizer", "Models", "LeftHand.fbx")
out_dir = os.path.join(project, "Assets", "HSE", "Textures", "Hands")
os.makedirs(out_dir, exist_ok=True)
RES = 2048

bpy.ops.wm.read_factory_settings(use_empty=True)
bpy.ops.import_scene.fbx(filepath=src)
hand = next(o for o in bpy.context.scene.objects if o.type == "MESH")
me = hand.data

# Linear skin tone (about sRGB 196, 156, 136); Unity tints it per patient-neutral nurse hands.
base = Vector((0.55, 0.33, 0.25))
col_layer = me.color_attributes.new("Skin", "FLOAT_COLOR", "POINT")
for i in range(len(me.vertices)):
    col_layer.data[i].color = (base.x, base.y, base.z, 1.0)
# ------------------------------------------------------------------ material: vertex colour + mottling, pore bump
mat = bpy.data.materials.new("HandSkinBake")
mat.use_nodes = True
nt = mat.node_tree
nt.nodes.clear()
out = nt.nodes.new("ShaderNodeOutputMaterial")
bsdf = nt.nodes.new("ShaderNodeBsdfPrincipled")
attr = nt.nodes.new("ShaderNodeVertexColor")
attr.layer_name = "Skin"
tex = nt.nodes.new("ShaderNodeTexCoord")
# Node textures work in object space; scale them by the mesh's own size so the look is unit-independent.
lc = sum((v.co for v in me.vertices), Vector()) / len(me.vertices)
local_size = max((v.co - lc).length for v in me.vertices)

noise_big = nt.nodes.new("ShaderNodeTexNoise")
noise_big.inputs["Scale"].default_value = 6.0 / local_size
noise_big.inputs["Detail"].default_value = 4
mix = nt.nodes.new("ShaderNodeMix")
mix.data_type = "RGBA"
mix.blend_type = "MULTIPLY"
mix.inputs["Factor"].default_value = 0.18
nt.links.new(tex.outputs["Object"], noise_big.inputs["Vector"])
nt.links.new(attr.outputs["Color"], mix.inputs["A"])
nt.links.new(noise_big.outputs["Color"], mix.inputs["B"])
nt.links.new(mix.outputs["Result"], bsdf.inputs["Base Color"])

pores = nt.nodes.new("ShaderNodeTexVoronoi")
pores.inputs["Scale"].default_value = 600.0 / local_size
fine = nt.nodes.new("ShaderNodeTexNoise")
fine.inputs["Scale"].default_value = 220.0 / local_size
fine.inputs["Detail"].default_value = 6
add = nt.nodes.new("ShaderNodeMath")
add.operation = "ADD"
bump = nt.nodes.new("ShaderNodeBump")
bump.inputs["Strength"].default_value = 0.35
bump.inputs["Distance"].default_value = 0.004 * local_size
nt.links.new(tex.outputs["Object"], pores.inputs["Vector"])
nt.links.new(tex.outputs["Object"], fine.inputs["Vector"])
nt.links.new(pores.outputs["Distance"], add.inputs[0])
nt.links.new(fine.outputs["Fac"], add.inputs[1])
nt.links.new(add.outputs["Value"], bump.inputs["Height"])
nt.links.new(bump.outputs["Normal"], bsdf.inputs["Normal"])
nt.links.new(bsdf.outputs["BSDF"], out.inputs["Surface"])
hand.data.materials.clear()
hand.data.materials.append(mat)

# ------------------------------------------------------------------ bake
scene = bpy.context.scene
scene.render.engine = "CYCLES"
scene.cycles.samples = 4
scene.cycles.device = "CPU"
bpy.ops.object.select_all(action="DESELECT")
hand.select_set(True)
bpy.context.view_layer.objects.active = hand


def bake(kind, name, colorspace):
    img = bpy.data.images.new(name, RES, RES, alpha=False, float_buffer=False)
    img.colorspace_settings.name = colorspace
    node = nt.nodes.new("ShaderNodeTexImage")
    node.image = img
    nt.nodes.active = node
    if kind == "DIFFUSE":
        scene.render.bake.use_pass_direct = False
        scene.render.bake.use_pass_indirect = False
        scene.render.bake.use_pass_color = True
    scene.render.bake.margin = 16
    scene.render.bake.normal_space = "TANGENT"
    bpy.ops.object.bake(type=kind)
    if kind == "DIFFUSE":
        # Texels outside the UV islands stay black; fill them with skin so mip levels and other hand meshes
        # sampling there never show dark seams.
        import numpy as np
        px = np.empty(RES * RES * 4, dtype=np.float32)
        img.pixels.foreach_get(px)
        px = px.reshape(-1, 4)
        empty = px[:, :3].sum(axis=1) < 0.02
        px[empty, :3] = px[~empty, :3].mean(axis=0)  # average baked skin tone
        img.pixels.foreach_set(px.ravel())
    img.filepath_raw = os.path.join(out_dir, name + ".png")
    img.file_format = "PNG"
    img.save()
    nt.nodes.remove(node)
    print("[HSE] baked", img.filepath_raw)


bake("DIFFUSE", "HandSkin_Albedo", "sRGB")
bake("NORMAL", "HandSkin_Normal", "Non-Color")
