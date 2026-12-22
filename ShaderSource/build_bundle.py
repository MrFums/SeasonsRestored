#!/usr/bin/env python3
"""Builds snowcover.bundle from SnowCover.hlsl, with no Unity editor.

The shader is compiled by Microsoft's d3dcompiler_47.dll (what Unity itself uses) and written into an AssetBundle in the
game's own engine version. The bundle's type descriptions (Unity's, not the game's content) are read from a bundle of the
installed game, so the result always matches the engine it will be loaded by. Nothing of the game's goes in the output.

  python build_bundle.py <EscapeFromTarkov_Data>/StreamingAssets/Windows/shaders [out.bundle]

Needs UnityPy 1.25 or later and lz4. On Windows the compiler is called directly. Elsewhere set SW_COMPILER to a command
that is run as: <command> c in.hlsl out.dxbc entry target
"""
import copy, hashlib, os, re, struct, subprocess, sys, tempfile

import lz4.block
import UnityPy

HERE = os.path.dirname(os.path.abspath(__file__))
NAME = "Hidden/SeasonsRestored/SnowCover"
BUNDLE = "seasonsrestored_snowcover5"     # the length keeps the objects on the 16-byte steps Unity puts them on (checked below)
ASSET = "assets/seasonsrestored/snowcover.shader"
BLOB_VERSION = 202012090            # the program format of Unity 2021 to 6000.5
D3D11 = 4                           # platform number of D3D11 programs
VS50, PS50 = 16, 18                 # GpuProgramType
REQUIREMENTS = 1101803              # shader model 5.0's feature bits
STEREO = ["STEREO_INSTANCING_ON", "UNITY_SINGLE_PASS_STEREO", "STEREO_MULTIVIEW_ON", "STEREO_CUBEMAP_RENDER_ON"]


# ---- compiling

def compile_windows(source, entry, target):
    import ctypes as c
    dll = c.WinDLL("d3dcompiler_47.dll")
    def call(blob, index, restype):
        table = c.cast(blob, c.POINTER(c.POINTER(c.c_void_p))).contents
        return c.WINFUNCTYPE(restype, c.c_void_p)(table[index])(blob)
    def data(blob):
        return c.string_at(call(blob, 3, c.c_void_p), call(blob, 4, c.c_size_t))
    code, errors, bare = c.c_void_p(), c.c_void_p(), c.c_void_p()
    dll.D3DCompile.argtypes = [c.c_char_p, c.c_size_t, c.c_char_p, c.c_void_p, c.c_void_p, c.c_char_p, c.c_char_p,
                               c.c_uint, c.c_uint, c.c_void_p, c.c_void_p]
    if dll.D3DCompile(source, len(source), b"SnowCover.hlsl", None, None, entry.encode(), target.encode(), 1 << 15, 0,
                      c.byref(code), c.byref(errors)) < 0:
        sys.exit(data(errors).decode(errors="replace") if errors else "the shader doesn't compile")
    raw = data(code)
    dll.D3DStripShader.argtypes = [c.c_char_p, c.c_size_t, c.c_uint, c.c_void_p]
    if dll.D3DStripShader(raw, len(raw), 3, c.byref(bare)) < 0:
        sys.exit("the compiled shader can't be stripped")
    return data(bare)


def compile_command(source, entry, target):
    with tempfile.TemporaryDirectory() as d:
        a, b = os.path.join(d, "in.hlsl"), os.path.join(d, "out.dxbc")
        with open(a, "wb") as f:
            f.write(source)
        run = subprocess.run(os.environ["SW_COMPILER"].split() + ["c", a, b, entry, target], capture_output=True, text=True)
        if run.returncode or not os.path.exists(b):
            sys.exit(run.stdout + run.stderr)
        with open(b, "rb") as f:
            return f.read()


def compiled(entry, target):
    with open(os.path.join(HERE, "SnowCover.hlsl"), "rb") as f:
        source = b"#define SW_BUNDLE 1\n" + f.read()
    code = compile_windows(source, entry, target) if os.name == "nt" else compile_command(source, entry, target)
    assert code[:4] == b"DXBC" and struct.unpack_from("<I", code, 24)[0] == len(code)
    return code


# ---- the program blob

def text(s):
    b = s.encode()
    return struct.pack("<i", len(b)) + b + b"\0" * (-len(b) % 4)


def parameters(buffers):
    # the pass's own list (below, "common") has every parameter, so this one only names the constant buffers
    out = struct.pack("<ii4i", BLOB_VERSION, 1 + len(buffers), 0, 0, 0, 0)
    for name, size in buffers:
        out += text(name) + struct.pack("<iii", size, 0, 0)
    return out + struct.pack("<i", 0)


def program(kind, code, textures, buffers, samplers):
    body = bytes([2, textures, buffers, samplers]) + bytes(34) + code
    head = struct.pack("<8i", BLOB_VERSION, kind, 0, 0, 0, 0, 0, len(body))
    return head + body + b"\0" * (-len(body) % 4) + struct.pack("<ii", 0, 0)      # no vertex channels


def blob(entries):
    at, table, data = 4 + 12 * len(entries), b"", b""
    for e in entries:
        table += struct.pack("<iii", at + len(data), len(e), 0)
        data += e
    return struct.pack("<i", len(entries)) + table + data


# ---- the Shader object

def val(v):
    return {"val": float(v), "name": "<noninit>"}


def blend(src=1, dst=0, src_a=1, dst_a=0):
    return {"srcBlend": val(src), "destBlend": val(dst), "srcBlendAlpha": val(src_a), "destBlendAlpha": val(dst_a),
            "blendOp": val(0), "blendOpAlpha": val(0), "colMask": val(15)}


def stencil(comp):
    return {"pass": val(0), "fail": val(0), "zFail": val(0), "comp": val(comp)}


def no_parameters():
    return {"m_VectorParams": [], "m_MatrixParams": [], "m_TextureParams": [], "m_BufferParams": [],
            "m_ConstantBuffers": [], "m_ConstantBufferBindings": [], "m_UAVParams": [], "m_Samplers": []}


def no_program():
    return {"m_SubPrograms": [], "m_PlayerSubPrograms": [], "m_ParameterBlobIndices": [],
            "m_CommonParameters": no_parameters(), "m_SerializedKeywordStateMask": []}


def one_program(kind, params_at, program_at, common):
    return {"m_SubPrograms": [],
            "m_PlayerSubPrograms": [[], [], [], [{"m_BlobIndex": program_at, "m_KeywordIndices": [],
                                                  "m_ShaderRequirements": REQUIREMENTS, "m_GpuProgramType": kind}]],
            "m_ParameterBlobIndices": [[], [], [], [params_at]],
            "m_CommonParameters": common, "m_SerializedKeywordStateMask": [0, 1, 2, 3]}


# buffer: (name, size, [(vector, byte offset, components)], [(matrix, byte offset)]), in register order;
# texture: (name, sampler register or -1), in register order
def common_parameters(names, textures, buffers):
    def ix(n):
        return names.setdefault(n, len(names))
    p = no_parameters()
    for i, (name, sampler) in enumerate(textures):
        p["m_TextureParams"].append({"m_NameIndex": ix(name), "m_Index": i, "m_SamplerIndex": sampler,
                                     "m_MultiSampled": False, "m_Dim": 2})
    for i, (name, size, vectors, matrices) in enumerate(buffers):
        p["m_ConstantBuffers"].append({
            "m_NameIndex": ix(name),
            "m_MatrixParams": [{"m_NameIndex": ix(n), "m_Index": o, "m_ArraySize": 0, "m_Type": 0, "m_RowCount": 4} for n, o in matrices],
            "m_VectorParams": [{"m_NameIndex": ix(n), "m_Index": o, "m_ArraySize": 0, "m_Type": 0, "m_Dim": d} for n, o, d in vectors],
            "m_StructParams": [], "m_Size": size, "m_IsPartialCB": True})
        p["m_ConstantBufferBindings"].append({"m_NameIndex": ix(name), "m_Index": i, "m_ArraySize": 1})
    return p


def shader_pass(name, number, ztest, stencil_equal, blends, names, vertex, fragment):
    none = val(0)
    state = {"m_Name": name, "rtSeparateBlend": len(blends) > 1, "zClip": val(1), "zTest": val(ztest), "zWrite": none,
             "culling": none, "conservative": none, "offsetFactor": none, "offsetUnits": none, "alphaToMask": none,
             "stencilOp": stencil(3 if stencil_equal else 8), "stencilOpFront": stencil(8), "stencilOpBack": stencil(8),
             "stencilReadMask": val(3 if stencil_equal else 255), "stencilWriteMask": val(0 if stencil_equal else 255),
             "stencilRef": none,
             "fogStart": {"val": 0.0, "name": "unity_FogStart"}, "fogEnd": {"val": 0.0, "name": "unity_FogEnd"},
             "fogDensity": {"val": 0.0, "name": "unity_FogDensity"},
             "fogColor": {"x": none, "y": none, "z": none, "w": none, "name": "unity_FogColor"}, "fogMode": -1,
             "gpuProgramID": number, "m_Tags": {"tags": []}, "m_LOD": 0, "lighting": False}
    for i in range(8):
        state["rtBlend%d" % i] = blends[i] if i < len(blends) else blend()
    return {"m_NameIndices": sorted(names.items()), "m_Type": 0, "m_State": state, "m_ProgramMask": 6,
            "progVertex": vertex, "progFragment": fragment, "progGeometry": no_program(), "progHull": no_program(),
            "progDomain": no_program(), "progRayTracing": no_program(), "m_HasInstancingVariant": False,
            "m_HasProceduralInstancingVariant": False, "m_UseName": "", "m_Name": "", "m_TextureName": "", "m_Tags": {"tags": []}}


def prop(name, description, kind, value):
    p = {"m_Name": name, "m_Description": description, "m_Attributes": [], "m_Type": kind, "m_Flags": 0,
         "m_DefTexture": {"m_DefaultName": "", "m_TexDim": 1}}
    p.update({"m_DefValue[%d]" % i: float(v) for i, v in enumerate(value)})
    return p


def make_shader():
    vert, normals, cover = compiled("Vert", "vs_5_0"), compiled("FragNormals", "ps_5_0"), compiled("FragCover", "ps_5_0")
    buffers = [
        ("$Globals", 80, [("_SWSnowColor", 0, 4), ("_SWSnowParams", 16, 4), ("_SWSnowParams2", 32, 4), ("_MapStart", 48, 3),
                          ("_ThermalVisionOn", 60, 1), ("_MapScale", 64, 3)], []),
        ("UnityPerCamera", 144, [("_ZBufferParams", 112, 4)], []),
        ("UnityPerCameraRare", 352, [], [("unity_CameraToWorld", 288)]),
        ("UnityPerFrame", 368, [], [("glstate_matrix_projection", 80)]),
    ]
    entries = [parameters([]), program(VS50, vert, 0, 0, 0),
               parameters([]), program(PS50, normals, 1, 0, 0),
               parameters([(b[0], b[1]) for b in buffers]), program(PS50, cover, 4, 4, 1)]
    raw = blob(entries)
    packed = lz4.block.compress(raw, mode="high_compression", store_size=False)

    names0, names1 = {}, {}
    copy_common = common_parameters(names0, [("_CameraGBufferTexture2", -1)], [])
    cover_common = common_parameters(names1, [("_CameraDepthTexture", -1), ("_SWNormals", -1), ("_WeatherDepthMap", 0), ("_SWWater", -1)], buffers)
    lay = lambda a, b: blend(5, 10, a, b)                                    # SrcAlpha, OneMinusSrcAlpha; alpha apart
    passes = [
        shader_pass("CopyNormals", 9100001, 8, False, [blend()], names0,
                    one_program(VS50, 0, 1, no_parameters()), one_program(PS50, 2, 3, copy_common)),
        shader_pass("Cover", 9100002, 4, True, [lay(0, 1), lay(0, 10), lay(0, 1), lay(0, 1)], names1,
                    one_program(VS50, 0, 1, no_parameters()), one_program(PS50, 4, 5, cover_common)),
    ]
    guid = struct.unpack("<4I", hashlib.md5(NAME.encode()).digest())
    return {
        "m_Name": "",
        "m_ParsedForm": {
            "m_PropInfo": {"m_Props": [
                prop("_SWSnowColor", "Snow", 0, (0.70, 0.72, 0.75, 1)),
                prop("_SWSnowParams", "Amount, slope from, slope full, roof tolerance", 1, (0.6, 0.45, 0.8, 0.5)),
                prop("_SWSnowParams2", "Patch scale, evening, emission, depth tolerance", 1, (1, 0.85, 0, 0.0002))]},
            "m_SubShaders": [{"m_Passes": passes, "m_Tags": {"tags": []}, "m_LOD": 0}],
            "m_KeywordNames": STEREO, "m_KeywordFlags": [0] * 4, "m_Name": NAME, "m_CustomEditorName": "", "m_FallbackName": "",
            "m_Dependencies": [], "m_CustomEditorForRenderPipelines": [], "m_DisableNoSubshadersMessage": False},
        "platforms": [D3D11], "offsets": [[0]], "compressedLengths": [[len(packed)]], "decompressedLengths": [[len(raw)]],
        "compressedBlob": list(packed), "stageCounts": [2], "m_Dependencies": [], "m_NonModifiableTextures": [],
        "m_ShaderIsBaked": True, "m_AssetGUID": {"data[%d]" % i: v for i, v in enumerate(guid)},
        "m_AssetLocalIdentifierInFile": 4800000}


# ---- the bundle

def same_shape(a, b, path="Shader"):
    """Every field the engine's own type has, and no others."""
    if isinstance(b, dict):
        assert isinstance(a, dict) and set(a) == set(b), (path, set(a) ^ set(b))
        for k in b:
            same_shape(a[k], b[k], path + "." + k)
    elif isinstance(b, (list, tuple)) and a and b and isinstance(b[0], dict):
        for x in a:
            same_shape(x, b[0], path + "[]")


def main():
    template, out = sys.argv[1], sys.argv[2] if len(sys.argv) > 2 else os.path.join(HERE, "snowcover.bundle")
    env = UnityPy.load(template)
    bundle = env.file
    cab, asset = next((k, f) for k, f in bundle.files.items() if hasattr(f, "objects"))
    main_object = next(o for o in asset.objects.values() if o.type.name == "AssetBundle")
    holder = next(o for o in asset.objects.values() if o.type.name == "Shader" and len(o.read_typetree()["m_ParsedForm"]["m_PropInfo"]["m_Props"]) > 0)

    shader = make_shader()
    same_shape(shader, holder.read_typetree())
    keep = {main_object.path_id: main_object, 4800000: holder}
    listing = main_object.read_typetree()
    entry = {"preloadIndex": 0, "preloadSize": 1, "asset": {"m_FileID": 0, "m_PathID": 4800000}}
    listing.update({"m_Name": BUNDLE, "m_AssetBundleName": BUNDLE, "m_Dependencies": [],
                    "m_PreloadTable": [{"m_FileID": 0, "m_PathID": 4800000}], "m_Container": [(ASSET, entry)]})
    for k in ("m_SceneHashes",):
        if k in listing:
            listing[k] = []

    holder.path_id = 4800000
    asset.objects.clear()
    asset.objects.update(keep)
    holder.save_typetree(shader)
    main_object.save_typetree(listing)
    # only the two types in use
    used = [holder.type_id, main_object.type_id]
    asset.types = [asset.types[i] for i in used]
    holder.type_id, main_object.type_id = 0, 1

    bundle.files.clear()
    bundle.files["CAB-" + hashlib.md5(BUNDLE.encode()).hexdigest()] = asset
    asset.mark_changed()
    with open(out, "wb") as f:
        f.write(bundle.save(packer="original"))
    check(out, template, shader)
    print(out, os.path.getsize(out), "bytes")


def check(out, template, shader):
    """Read back: the engine version and types are the game's, the shader is what was written, the steps are right."""
    def only(path):
        b = UnityPy.load(path).file
        return b, next(f for f in b.files.values() if hasattr(f, "objects"))
    (a, new), (b, old) = only(out), only(template)
    assert a.version_engine == b.version_engine and a.dataflags == b.dataflags, "archive header"
    hashes = {t.class_id: t.old_type_hash for t in old.types}
    assert all(hashes[t.class_id] == t.old_type_hash for t in new.types), "types"
    assert all(o.byte_start % 16 == 0 for o in new.objects.values()), "alignment"
    read = next(o for o in new.objects.values() if o.type.name == "Shader").read_typetree()
    assert bytes(read["compressedBlob"]) == bytes(shader["compressedBlob"]) and read["m_ParsedForm"]["m_Name"] == NAME, "shader"


if __name__ == "__main__":
    main()
