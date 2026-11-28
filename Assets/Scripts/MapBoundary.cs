using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Scans the map once at load on a 1 m grid:
///  - Builds invisible walls along every edge where walkable ground stops (so nobody can walk or jump
///    off the map into the void). Walls are merged into long box colliders to keep the count low.
///  - Collects open, flat floor spots inside the main building that beacons can be moved to.
/// Runs identically on every peer (walls are local colliders; movement is owner-driven anyway).
/// </summary>
public static class MapBoundary
{
    // Scan area (covers the building, the lower road and the entrance stairs).
    const float MinX = -82f, MaxX = 34f, MinZ = -66f, MaxZ = 36f;
    const float Cell = 1f;
    const float RayTop = 2.5f, RayDepth = 9f;
    const float WallHeight = 7f, WallThickness = 0.4f;

    /// <summary>Anything below this is "fell out of the world"; players get put back on the map.</summary>
    public const float KillY = -12f;

    static bool s_Built;
    static readonly List<Vector3> s_BeaconSpots = new();
    public static IReadOnlyList<Vector3> BeaconSpots { get { EnsureBuilt(); return s_BeaconSpots; } }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void OnSceneLoaded()
    {
        s_Built = false;
        s_BeaconSpots.Clear();
        EnsureBuilt();
    }

    public static void EnsureBuilt()
    {
        if (s_Built) return;
        s_Built = true;

        int nx = Mathf.CeilToInt((MaxX - MinX) / Cell);
        int nz = Mathf.CeilToInt((MaxZ - MinZ) / Cell);
        var walk = new bool[nx, nz];
        var groundY = new float[nx, nz];
        var floorName = new string[nx, nz];
        bool anyWalk = false;

        for (int ix = 0; ix < nx; ix++)
        for (int iz = 0; iz < nz; iz++)
        {
            float x = MinX + (ix + 0.5f) * Cell, z = MinZ + (iz + 0.5f) * Cell;
            if (GroundAt(x, z, out RaycastHit h))
            {
                walk[ix, iz] = true;
                groundY[ix, iz] = h.point.y;
                floorName[ix, iz] = h.collider.name;
                anyWalk = true;
            }
        }
        if (!anyWalk) return; // scene without the map (e.g. a test scene)

        var root = new GameObject("MapBoundary_InvisibleWalls");
        root.hideFlags = HideFlags.DontSave;

        // Walls on the +X/-X faces of walkable cells: merge vertical runs along Z.
        for (int ix = 0; ix < nx; ix++)
        {
            for (int side = -1; side <= 1; side += 2)
            {
                int iz = 0;
                while (iz < nz)
                {
                    if (!IsEdge(walk, ix, iz, side, 0, nx, nz)) { iz++; continue; }
                    int start = iz; float minY = groundY[ix, iz];
                    while (iz < nz && IsEdge(walk, ix, iz, side, 0, nx, nz)) { minY = Mathf.Min(minY, groundY[ix, iz]); iz++; }
                    float x = MinX + (ix + 0.5f + side * 0.5f) * Cell;
                    float z0 = MinZ + start * Cell, z1 = MinZ + iz * Cell;
                    AddWall(root.transform, new Vector3(x, minY - 1f + WallHeight * 0.5f, (z0 + z1) * 0.5f),
                        new Vector3(WallThickness, WallHeight, z1 - z0));
                }
            }
        }
        // Walls on the +Z/-Z faces: merge runs along X.
        for (int iz = 0; iz < nz; iz++)
        {
            for (int side = -1; side <= 1; side += 2)
            {
                int ix = 0;
                while (ix < nx)
                {
                    if (!IsEdge(walk, ix, iz, 0, side, nx, nz)) { ix++; continue; }
                    int start = ix; float minY = groundY[ix, iz];
                    while (ix < nx && IsEdge(walk, ix, iz, 0, side, nx, nz)) { minY = Mathf.Min(minY, groundY[ix, iz]); ix++; }
                    float z = MinZ + (iz + 0.5f + side * 0.5f) * Cell;
                    float x0 = MinX + start * Cell, x1 = MinX + ix * Cell;
                    AddWall(root.transform, new Vector3((x0 + x1) * 0.5f, minY - 1f + WallHeight * 0.5f, z),
                        new Vector3(x1 - x0, WallHeight, WallThickness));
                }
            }
        }

        // Beacon spots: open, flat building floor at ground level, away from the fridge revive zone.
        for (int ix = 1; ix < nx - 1; ix += 2)
        for (int iz = 1; iz < nz - 1; iz += 2)
        {
            if (!walk[ix, iz]) continue;
            string n = floorName[ix, iz];
            if (n == null || !n.Contains("Floor")) continue;
            float y = groundY[ix, iz];
            if (Mathf.Abs(y) > 0.3f) continue;
            // Whole 3x3 neighbourhood must be walkable floor at the same height.
            bool ok = true;
            for (int dx = -1; dx <= 1 && ok; dx++)
            for (int dz = -1; dz <= 1 && ok; dz++)
                ok = walk[ix + dx, iz + dz] && Mathf.Abs(groundY[ix + dx, iz + dz] - y) < 0.1f;
            if (!ok) continue;
            var p = new Vector3(MinX + (ix + 0.5f) * Cell, y, MinZ + (iz + 0.5f) * Cell);
            if (Vector3.Distance(p, NetworkMatchState.FridgeZonePos) < 6f) continue;
            if (!IsClear(p)) continue;
            s_BeaconSpots.Add(p + Vector3.up * 0.03f);
        }
    }

    static bool GroundAt(float x, float z, out RaycastHit best)
    {
        best = default;
        var hits = Physics.RaycastAll(new Vector3(x, RayTop, z), Vector3.down, RayDepth, ~0, QueryTriggerInteraction.Ignore);
        float bestY = float.NegativeInfinity;
        for (int i = 0; i < hits.Length; i++)
        {
            var h = hits[i];
            if (h.normal.y < 0.6f) continue;
            if (h.collider.GetComponentInParent<NetworkPlayerController>() != null) continue;
            if (h.point.y > bestY) { bestY = h.point.y; best = h; }
        }
        return !float.IsNegativeInfinity(bestY);
    }

    static bool IsEdge(bool[,] walk, int ix, int iz, int dx, int dz, int nx, int nz)
    {
        if (!walk[ix, iz]) return false;
        int jx = ix + dx, jz = iz + dz;
        if (jx < 0 || jz < 0 || jx >= nx || jz >= nz) return true;
        return !walk[jx, jz];
    }

    static void AddWall(Transform parent, Vector3 center, Vector3 size)
    {
        var go = new GameObject("InvisibleWall");
        go.transform.SetParent(parent, false);
        go.transform.position = center;
        go.layer = 2; // Ignore Raycast: shots, aim and morph rays pass through
        var bc = go.AddComponent<BoxCollider>();
        bc.size = size;
    }

    static readonly Collider[] s_Overlap = new Collider[16];

    /// <summary>Nothing solid within ~1.4 m (furniture, walls, counters) between knee and head height.</summary>
    static bool IsClear(Vector3 p)
    {
        int n = Physics.OverlapBoxNonAlloc(p + Vector3.up * 1.15f, new Vector3(1.4f, 0.85f, 1.4f), s_Overlap,
            Quaternion.identity, ~0, QueryTriggerInteraction.Ignore);
        for (int i = 0; i < n; i++)
        {
            var c = s_Overlap[i];
            if (c.GetComponentInParent<NetworkPlayerController>() != null) continue;
            if (c.GetComponentInParent<BeaconStationVisual>() != null) continue;
            if (c.name == "InvisibleWall") continue;
            return false;
        }
        return true;
    }

    /// <summary>Two random beacon spots at least <paramref name="minApart"/> metres apart (the farthest pair found
    /// if that's impossible), each preferably moved away from its previous position.</summary>
    public static bool PickBeaconPair(Vector3 prev1, Vector3 prev2, float minApart, out Vector3 a, out Vector3 b)
    {
        a = prev1; b = prev2;
        var spots = BeaconSpots;
        if (spots.Count < 2) return false;
        float bestD = -1f;
        for (int attempt = 0; attempt < 60; attempt++)
        {
            var p1 = spots[Random.Range(0, spots.Count)];
            var p2 = spots[Random.Range(0, spots.Count)];
            float d = Flat(p1, p2);
            bool moved = Flat(p1, prev1) > 8f && Flat(p2, prev2) > 8f;
            float score = d + (moved ? 1000f : 0f);
            if (score > bestD) { bestD = score; a = p1; b = p2; }
            if (d >= minApart && moved) return true;
        }
        return true;
    }

    static float Flat(Vector3 p, Vector3 q) => new Vector2(p.x - q.x, p.z - q.z).magnitude;
}
