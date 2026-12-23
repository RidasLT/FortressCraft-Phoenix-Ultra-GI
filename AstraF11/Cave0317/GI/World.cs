using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using C = InferSSD.PhoenixUltraGI.Shaders.PhoenixShaderContract;

namespace PhoenixUltraGI
{
    // Stage 0.6-T3 scene data for Route C, read from the game's own block data on the main thread in
    // Update only. Nothing here is written back to the game, nothing calls GetSegment / GetCube
    // (both call Segment.PreventCleanup, which has side effects): segments are looked up in the
    // public frustrum array with the same index arithmetic and accepted only if their base matches.
    internal sealed class VoxelWindow
    {
        private const int N = C.GiVolumeSize, S = C.GiSegment, Per = N / S, Segments = Per * Per * Per;
        private readonly ushort[] staging = new ushort[N * N * N];
        internal readonly uint[] Packed = new uint[N * N * N / 2];
        readonly Variants variants;
        internal VoxelWindow(Variants map) { variants=map; }
        internal bool GeometryChanged;
        private long bx, by, bz;
        private int cursor = -1, missing, empty, copied;
        private double nextRefresh;
        // Committed snapshot: what the GPU types buffer holds after the last upload.
        internal long OriginX, OriginY, OriginZ;
        internal bool Committed;
        internal int Commits, Missing, Empty, Copied;

        // Advances the incremental copy. Returns true when a complete snapshot is packed and must be
        // uploaded now (the committed origin changes with it).
        internal bool Step(WorldFrustrum f, long camX, long camY, long camZ, double now)
        {
            if (cursor < 0)
            {
                long ox = C.GiWindowOrigin(camX), oy = C.GiWindowOrigin(camY), oz = C.GiWindowOrigin(camZ);
                bool moved = !Committed || ox != OriginX || oy != OriginY || oz != OriginZ;
                if (!moved && now < nextRefresh) return false;
                bx = ox; by = oy; bz = oz;
                cursor = 0;
                missing = empty = copied = 0;
            }
            int end = Math.Min(Segments, cursor + C.GiSegmentsPerFrame);
            for (; cursor < end; cursor++) CopySegment(f, cursor);
            if (cursor < Segments) return false;
            // Compare the overlapping world cells near the viewer before replacing the snapshot.
            // A ring scroll by itself must not erase history. Changes in the GI support do.
            GeometryChanged=false;
            if(Committed) {
                int dx=(int)(bx-OriginX),dy=(int)(by-OriginY),dz=(int)(bz-OriginZ);
                int cx=(int)(camX-bx),cy=(int)(camY-by),cz=(int)(camZ-bz);
                for(int z=Math.Max(0,cz-36);z<Math.Min(N,cz+37) && !GeometryChanged;z++)
                for(int y=Math.Max(0,cy-36);y<Math.Min(N,cy+37) && !GeometryChanged;y++) {
                    if((uint)(y+dy)>=N || (uint)(z+dz)>=N)continue;
                    int start=Math.Max(Math.Max(0,cx-36),-dx);
                    int limit=Math.Min(Math.Min(N,cx+37),N-dx);
                    int prior=C.GiLinear(0,y+dy,z+dz)+dx,cur=C.GiLinear(0,y,z);
                    for(int x=start;x<limit;x++) {
                        int old=prior+x;
                        if((ushort)(Packed[old>>1]>>((old&1)*16))!=staging[cur+x]){GeometryChanged=true;break;}
                    }
                }
            }
            for (int i = 0; i < Packed.Length; i++) Packed[i] = staging[2 * i] | ((uint)staging[2 * i + 1] << 16);
            OriginX = bx; OriginY = by; OriginZ = bz;
            Committed = true;
            Commits++;
            Missing = missing; Empty = empty; Copied = copied;
            cursor = -1;
            nextRefresh = now + C.GiTypesRefreshSeconds;
            return true;
        }

        private void CopySegment(WorldFrustrum f, int i)
        {
            int sx = i % Per, sy = i / Per % Per, sz = i / (Per * Per);
            var seg = Lookup(f, bx + sx * S, by + sy * S, bz + sz * S);
            var cubes = seg?.maCubes;
            var data=seg?.maCubeData;
            // Unknown (not loaded, not generated, retiring): cube type 0 (Null) = no occluder, no
            // receiver. Empty: air (1), as Segment.GetCube reports.
            ushort fill = seg == null || !seg.mbInitialGenerationComplete || seg.mbDestroyed || seg.IsRetiring ? (ushort)0 :
                seg.mbIsEmpty ? (ushort)1 : cubes == null || cubes.Length < S * S * S ? (ushort)0 : ushort.MaxValue;
            if (fill == 0) missing++; else if (fill == 1) empty++; else copied++;
            for (int y = 0; y < S; y++)
                for (int z = 0; z < S; z++)
                {
                    int row = C.GiLinear(sx * S, sy * S + y, sz * S + z);
                    if (fill != ushort.MaxValue) { for (int x = 0; x < S; x++) staging[row + x] = fill; continue; }
                    int src = (y << 8) + (z << 4);
                    for (int x=0;x<S;x++) {
                        ushort t=cubes[src+x];
                        staging[row+x]=variants.Resolve(t,data,src+x);
                    }
                }
        }

        // Repair the near cube after each incremental commit as well as between commits.
        // Update only our own packed snapshot, never the game's segment arrays.
        internal bool RefreshNear(WorldFrustrum f,long cx,long cy,long cz)
        {
            if(!Committed)return false;
            bool changed=false;
            for(long y=cy-6;y<=cy+6;y++) for(long z=cz-6;z<=cz+6;z++)
            for(long x=cx-6;x<=cx+6;x++) {
                int i=(int)(x-OriginX),j=(int)(y-OriginY),k=(int)(z-OriginZ);
                if((uint)i>=N || (uint)j>=N || (uint)k>=N)continue;
                var seg=Lookup(f,x & ~15L,y & ~15L,z & ~15L);
                ushort value=0;
                if(seg!=null && seg.mbInitialGenerationComplete && !seg.mbDestroyed && !seg.IsRetiring) {
                    int src=((j&15)<<8)+((k&15)<<4)+(i&15);
                    var cubes=seg.maCubes;
                    if(seg.mbIsEmpty)value=1;
                    else if(cubes!=null && cubes.Length>=4096)value=variants.Resolve(cubes[src],seg.maCubeData,src);
                }
                int index=C.GiLinear(i,j,k),shift=(index&1)*16;
                uint old=Packed[index>>1];
                if(((old>>shift)&65535u)==value)continue;
                Packed[index>>1]=(old & ~(65535u<<shift)) | ((uint)value<<shift);
                changed=true;
            }
            return changed;
        }

        // Same arithmetic as WorldFrustrum.GetSegment / GetSegmentLocal without PreventCleanup.
        internal static Segment Lookup(WorldFrustrum f, long x, long y, long z)
        {
            var arr = f?.maSegments;
            int dim = f == null ? 0 : f.mnLoadDim;
            if (arr == null || dim <= 0) return null;
            long lx = x - f.mArrayOffsetX, ly = y - f.mArrayOffsetY, lz = z - f.mArrayOffsetZ;
            long span = (long)dim * S;
            if (lx < 0 || ly < 0 || lz < 0 || lx >= span || ly >= span || lz >= span) return null;
            long index = (ly >> 4) * f.mnLoadDimSquare + (lz >> 4) * dim + (lx >> 4);
            if (index < 0 || index >= arr.Length) return null;
            var s = arr[index];
            return s != null && s.baseX == x && s.baseY == y && s.baseZ == z ? s : null;
        }
    }

    // Per cube type palette inputs: atlas tile rects (uv) for top/side/bottom and occlusion flags.
    // Preserve original type IDs. Only unpublished null entries serve as internal
    // palette slots. Never pass a remapped ID back to TerrainData.
    internal sealed class Variants
    {
        internal readonly (ushort from,ushort slot)[][] table;
        internal readonly bool[] reserved;
        internal Variants(int n) { table=new (ushort,ushort)[n][]; reserved=new bool[n]; }
        internal ushort Resolve(ushort t,CubeData[] data,int index)
        {
            if(t>=table.Length || reserved[t])return 0;
            var rows=table[t];
            if(rows==null || data==null || index>=data.Length)return t;
            ushort v=data[index].mValue;
            for(int i=rows.Length-1;i>=0;i--)if(v>=rows[i].from)return rows[i].slot;
            return t;
        }
    }
    internal static class Palette
    {
        internal static string Build(int atlasW, int atlasH, out Vector4[] rects, out uint[] flags, out int types,
            out int occluders, out int receivers, out Variants variants)
        {
            variants=null; rects = null; flags = null; types = occluders = receivers = 0;
            var entries = TerrainData.mEntries;
            if (entries == null || entries.Length < 2) return "terrain data unavailable";
            types = Math.Min(entries.Length, C.GiMaxCubeTypes);
            rects = new Vector4[types * C.GiPaletteFaces];
            flags = new uint[types];
            for (int t = 0; t < types; t++)
            {
                var e = entries[t];
                if (e == null) continue;
                bool solid = At(CubeHelper.mabIsCubeTypeSolid, t), transparent = At(CubeHelper.mabIsCubeTypeTransparent, t);
                bool glass = At(CubeHelper.mabIsCubeTypeGlass, t), hollow = At(CubeHelper.mabIsCubeTypeHollow, t);
                bool obj = At(CubeHelper.mabHasObject, t);
                bool occluder = solid && !transparent && !glass;
                bool receiver = occluder && !obj && !hollow;
                flags[t] = (occluder ? (uint)C.GiFlagOccluder : 0u) | (receiver ? (uint)C.GiFlagReceiver : 0u);
                if (occluder) occluders++;
                if (receiver) receivers++;
                ushort v = TerrainData.GetDefaultValue((ushort)t);
                Rect(rects, t * 3 + 0, atlasW, atlasH, TerrainData.GetTopTexture(t, v));
                Rect(rects, t * 3 + 1, atlasW, atlasH, TerrainData.GetSideTexture(t, v));
                Rect(rects, t * 3 + 2, atlasW, atlasH, TerrainData.GetBottomTexture(t, v));
            }
            variants=new Variants(types);
            int free=types-1;
            for(int t=2;t<types;t++){
                if(entries[t]==null || (flags[t]&C.GiFlagReceiver)==0)continue;
                var e=entries[t];
                if((e.Stages?.Count??0)+(e.Values?.Count??0)==0)continue;
                var starts=new SortedSet<int>{0};
                if(e.Stages!=null)foreach(var r in e.Stages){starts.Add(r.RangeMinimum);starts.Add(r.RangeMaximum+1);}
                if(e.Values!=null)foreach(var r in e.Values){starts.Add(r.Value);starts.Add(r.Value+1);}
                var rows=new List<(ushort,ushort)>();
                var slots=new Dictionary<(int,int,int),ushort>();
                (int,int,int) Tiles(ushort value)=>(TerrainData.GetTopTexture(t,value),TerrainData.GetSideTexture(t,value),TerrainData.GetBottomTexture(t,value));
                slots[Tiles(TerrainData.GetDefaultValue((ushort)t))]=(ushort)t;
                foreach(int v in starts){
                    if(v>65535)break;
                    var key=Tiles((ushort)v);
                    if(!slots.TryGetValue(key,out ushort slot)){
                        while(free>1 && entries[free]!=null)free--;
                        if(free<=1)return "no unused terrain palette slots";
                        slot=(ushort)free--; slots[key]=slot; variants.reserved[slot]=true;
                        flags[slot]=flags[t];
                        Rect(rects,3*slot,atlasW,atlasH,key.Item1);
                        Rect(rects,3*slot+1,atlasW,atlasH,key.Item2);
                        Rect(rects,3*slot+2,atlasW,atlasH,key.Item3);
                    }
                    rows.Add(((ushort)v,slot));
                }
                variants.table[t]=rows.ToArray();
            }
            return receivers == 0 ? "no receiving block types" : null;
        }

        private static bool At(bool[] a, int i) => a != null && i < a.Length && a[i];

        private static void Rect(Vector4[] rects, int i, int w, int h, int sprite)
        {
            // 0.3.7: TerrainUVCoord rows count from the top of the atlas image; Unity uv from the bottom.
            // Without the flip every tile averaged the mirrored row (0.3.4-0.3.6 blue albedo).
            var r = C.GiAtlasUv(w, h, sprite);
            rects[i] = r == null ? new Vector4(0, 0, 0, 0) : new Vector4(r[0], r[1], r[2], r[3]);
        }

        // The terrain atlas of the segment material: a 2D texture of exactly the size the game's
        // UV generator assumes. Anything else is a blocker (no guessing at another layout).
        internal static Texture Atlas(out string why)
        {
            why = null;
            var creator = SegmentMeshCreator.instance;
            var mat = creator == null ? null : creator.segmentMaterial;
            if (mat == null) { why = "segment material unavailable"; return null; }
            int w = creator.currentMaterialWidth, h = creator.currentMaterialHeight;
            if (w < C.GiAtlasTile || h < C.GiAtlasTile) { why = "atlas size unknown"; return null; }
            bool Fits(Texture t) => t != null && t.dimension == TextureDimension.Tex2D && t.width == w && t.height == h;
            // The live 0.3.4 session confirmed this diffuse map and hardware sRGB decode.
            // Dimensions alone also match packed material/normal textures.
            foreach(string property in mat.GetTexturePropertyNames())
            {
                var t=mat.GetTexture(property);
                if (Fits(t) && t.name=="TB_diffuse" &&
                    UnityEngine.Experimental.Rendering.GraphicsFormatUtility.IsSRGBFormat(t.graphicsFormat)) return t;
            }
            why = "Expected TB_diffuse sRGB terrain atlas is missing";
            return null;
        }
    }
}

