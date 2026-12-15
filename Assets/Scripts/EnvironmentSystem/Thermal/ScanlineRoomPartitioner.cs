using System;
using System.Collections.Generic;
using UnityEngine;


/// <summary>
/// 基于二维水平扫描线（Scanline Span）与并查集的房间区域划分器。
/// 输入墙体包围盒列表后，自动识别各封闭房间的坐标范围、网格掩码与相邻墙体。
/// </summary>
public class ScanlineRoomPartitioner
{
    public const int CELL_WALL = -2;
    public const int CELL_OUTDOOR = -1;

    private struct ScanlineSpan
    {
        public int row;
        public int startCol;
        public int endCol;
        public int spanId;
        public bool touchesBoundary;
    }

    private float _minX;
    private float _minZ;
    private float _cellSize;
    private int _cols;
    private int _rows;
    private float _floorMinY;
    private float _ceilingMaxY;
    private int[] _cellRoomIds;

    private readonly List<RoomThermalRegion> _rooms = new List<RoomThermalRegion>();
    private readonly Dictionary<int, RoomThermalRegion> _roomById = new Dictionary<int, RoomThermalRegion>();

    public int GridCols => _cols;
    public int GridRows => _rows;
    public float CellSize => _cellSize;
    public IReadOnlyList<RoomThermalRegion> Rooms => _rooms;


    public List<RoomThermalRegion> BuildRooms(
        List<WallThermalSegment> walls,
        Bounds houseBounds,
        Dictionary<string, Vector3> roomAnchors,
        float cellSize = 0.25f)
    {
        _rooms.Clear();
        _roomById.Clear();

        _cellSize = Mathf.Clamp(cellSize, 0.08f, 1.0f);
        float margin = _cellSize * 2f;

        _minX = houseBounds.min.x - margin;
        _minZ = houseBounds.min.z - margin;
        float maxX = houseBounds.max.x + margin;
        float maxZ = houseBounds.max.z + margin;

        _floorMinY = houseBounds.min.y;
        _ceilingMaxY = Mathf.Max(houseBounds.max.y, _floorMinY + 2.8f);

        _cols = Mathf.Max(4, Mathf.CeilToInt((maxX - _minX) / _cellSize));
        _rows = Mathf.Max(4, Mathf.CeilToInt((maxZ - _minZ) / _cellSize));
        _cellRoomIds = new int[_cols * _rows];

        for (int i = 0; i < _cellRoomIds.Length; i++)
        {
            _cellRoomIds[i] = CELL_OUTDOOR;
        }

        // 1. 将墙体投影并光栅化到二维 XZ 扫描网格
        if (walls != null)
        {
            for (int w = 0; w < walls.Count; w++)
            {
                WallThermalSegment wall = walls[w];
                if (wall == null)
                {
                    continue;
                }

                RasterizeWall(wall.worldBounds);
            }
        }

        // 2. 逐行扫描线提取连续非墙体区间（Scanline Spans）
        List<List<ScanlineSpan>> rowSpans = new List<List<ScanlineSpan>>(_rows);
        List<ScanlineSpan> allSpans = new List<ScanlineSpan>();

        for (int r = 0; r < _rows; r++)
        {
            List<ScanlineSpan> spansInRow = new List<ScanlineSpan>();
            int c = 0;
            while (c < _cols)
            {
                while (c < _cols && _cellRoomIds[r * _cols + c] == CELL_WALL)
                {
                    c++;
                }

                if (c >= _cols)
                {
                    break;
                }

                int startCol = c;
                while (c < _cols && _cellRoomIds[r * _cols + c] != CELL_WALL)
                {
                    c++;
                }

                int endCol = c - 1;
                bool boundary = r == 0 || r == _rows - 1 || startCol == 0 || endCol == _cols - 1;
                ScanlineSpan span = new ScanlineSpan
                {
                    row = r,
                    startCol = startCol,
                    endCol = endCol,
                    spanId = allSpans.Count,
                    touchesBoundary = boundary
                };

                spansInRow.Add(span);
                allSpans.Add(span);
            }

            rowSpans.Add(spansInRow);
        }

        // 3. 对相邻扫描行中横向重叠的区间执行并查集合并
        int[] parent = new int[allSpans.Count];
        bool[] rootIsOutdoor = new bool[allSpans.Count];
        for (int i = 0; i < allSpans.Count; i++)
        {
            parent[i] = i;
            rootIsOutdoor[i] = allSpans[i].touchesBoundary;
        }

        for (int r = 1; r < _rows; r++)
        {
            List<ScanlineSpan> prevRow = rowSpans[r - 1];
            List<ScanlineSpan> currRow = rowSpans[r];

            int i = 0;
            int j = 0;
            while (i < prevRow.Count && j < currRow.Count)
            {
                ScanlineSpan a = prevRow[i];
                ScanlineSpan b = currRow[j];

                if (a.startCol <= b.endCol && b.startCol <= a.endCol)
                {
                    Union(parent, rootIsOutdoor, a.spanId, b.spanId);
                }

                if (a.endCol < b.endCol)
                {
                    i++;
                }
                else
                {
                    j++;
                }
            }
        }

        // 4. 过滤室外连通分量与极小噪点，生成封闭室内房间区域
        Dictionary<int, int> rootToRoomId = new Dictionary<int, int>();
        Dictionary<int, List<ScanlineSpan>> roomSpans = new Dictionary<int, List<ScanlineSpan>>();

        for (int i = 0; i < allSpans.Count; i++)
        {
            int root = Find(parent, i);
            if (rootIsOutdoor[root])
            {
                continue;
            }

            if (!rootToRoomId.TryGetValue(root, out int roomId))
            {
                roomId = rootToRoomId.Count;
                rootToRoomId[root] = roomId;
                roomSpans[roomId] = new List<ScanlineSpan>();
            }

            roomSpans[roomId].Add(allSpans[i]);
        }

        int minRoomCells = Mathf.Max(2, Mathf.RoundToInt(0.4f / (_cellSize * _cellSize)));
        int nextValidRoomId = 0;

        foreach (KeyValuePair<int, List<ScanlineSpan>> kvp in roomSpans)
        {
            List<ScanlineSpan> spans = kvp.Value;
            int totalCells = 0;
            int minCol = int.MaxValue;
            int maxCol = int.MinValue;
            int minRow = int.MaxValue;
            int maxRow = int.MinValue;
            double sumX = 0d;
            double sumZ = 0d;

            for (int s = 0; s < spans.Count; s++)
            {
                ScanlineSpan span = spans[s];
                int len = span.endCol - span.startCol + 1;
                totalCells += len;
                if (span.startCol < minCol) minCol = span.startCol;
                if (span.endCol > maxCol) maxCol = span.endCol;
                if (span.row < minRow) minRow = span.row;
                if (span.row > maxRow) maxRow = span.row;

                float spanCenterX = _minX + ((span.startCol + span.endCol + 1) * 0.5f) * _cellSize;
                float spanCenterZ = _minZ + (span.row + 0.5f) * _cellSize;
                sumX += spanCenterX * len;
                sumZ += spanCenterZ * len;
            }

            if (totalCells < minRoomCells)
            {
                continue;
            }

            int assignedRoomId = nextValidRoomId++;
            for (int s = 0; s < spans.Count; s++)
            {
                ScanlineSpan span = spans[s];
                int rowOffset = span.row * _cols;
                for (int c = span.startCol; c <= span.endCol; c++)
                {
                    _cellRoomIds[rowOffset + c] = assignedRoomId;
                }
            }

            float rectMinX = _minX + minCol * _cellSize;
            float rectMinZ = _minZ + minRow * _cellSize;
            float rectWidth = (maxCol - minCol + 1) * _cellSize;
            float rectHeight = (maxRow - minRow + 1) * _cellSize;

            RoomThermalRegion region = new RoomThermalRegion
            {
                roomId = assignedRoomId,
                roomName = $"Room_{assignedRoomId}",
                xzBounds = new Rect(rectMinX, rectMinZ, rectWidth, rectHeight),
                minY = _floorMinY,
                maxY = _ceilingMaxY,
                center = new Vector3((float)(sumX / totalCells), (_floorMinY + _ceilingMaxY) * 0.5f, (float)(sumZ / totalCells)),
                cellCount = totalCells
            };

            _rooms.Add(region);
            _roomById[assignedRoomId] = region;
        }

        // 5. 为划分出的房间匹配 ID 表名称（TopLeft / BottomMiddle 等）
        AssignRoomNames(roomAnchors, houseBounds);

        // 6. 建立墙体与两侧房间的邻接关系
        BindWallsToRooms(walls);

        return new List<RoomThermalRegion>(_rooms);
    }


    public int GetRoomIdAt(Vector3 worldPoint)
    {
        return GetRoomIdAt(worldPoint.x, worldPoint.z);
    }


    public int GetRoomIdAt(float worldX, float worldZ)
    {
        if (_cellRoomIds == null || _cols <= 0 || _rows <= 0)
        {
            return CELL_OUTDOOR;
        }

        int col = Mathf.FloorToInt((worldX - _minX) / _cellSize);
        int row = Mathf.FloorToInt((worldZ - _minZ) / _cellSize);
        if (col < 0 || col >= _cols || row < 0 || row >= _rows)
        {
            return CELL_OUTDOOR;
        }

        int direct = _cellRoomIds[row * _cols + col];
        if (direct >= 0)
        {
            return direct;
        }

        // 若采样点刚好落在墙体表面上，检查一圈邻居以兼容紧贴墙边的采样
        if (direct == CELL_WALL)
        {
            for (int dr = -1; dr <= 1; dr++)
            {
                for (int dc = -1; dc <= 1; dc++)
                {
                    int nr = row + dr;
                    int nc = col + dc;
                    if (nr >= 0 && nr < _rows && nc >= 0 && nc < _cols)
                    {
                        int neighbor = _cellRoomIds[nr * _cols + nc];
                        if (neighbor >= 0)
                        {
                            return neighbor;
                        }
                    }
                }
            }
        }

        return CELL_OUTDOOR;
    }


    public bool TryGetRoomById(int roomId, out RoomThermalRegion room)
    {
        return _roomById.TryGetValue(roomId, out room);
    }


    public bool TryGetRoomByName(string roomName, out RoomThermalRegion room)
    {
        for (int i = 0; i < _rooms.Count; i++)
        {
            if (string.Equals(_rooms[i].roomName, roomName, StringComparison.OrdinalIgnoreCase))
            {
                room = _rooms[i];
                return true;
            }
        }

        room = null;
        return false;
    }


    private void RasterizeWall(Bounds wallBounds)
    {
        // 稍微向内收窄半个像素误差或向外扩 0.04m 以避免细墙漏缝
        float pad = Mathf.Min(0.05f, _cellSize * 0.25f);
        int minCol = Mathf.Clamp(Mathf.FloorToInt((wallBounds.min.x - pad - _minX) / _cellSize), 0, _cols - 1);
        int maxCol = Mathf.Clamp(Mathf.FloorToInt((wallBounds.max.x + pad - _minX) / _cellSize), 0, _cols - 1);
        int minRow = Mathf.Clamp(Mathf.FloorToInt((wallBounds.min.z - pad - _minZ) / _cellSize), 0, _rows - 1);
        int maxRow = Mathf.Clamp(Mathf.FloorToInt((wallBounds.max.z + pad - _minZ) / _cellSize), 0, _rows - 1);

        for (int r = minRow; r <= maxRow; r++)
        {
            int rowOffset = r * _cols;
            for (int c = minCol; c <= maxCol; c++)
            {
                _cellRoomIds[rowOffset + c] = CELL_WALL;
            }
        }
    }


    private void AssignRoomNames(Dictionary<string, Vector3> roomAnchors, Bounds houseBounds)
    {
        HashSet<string> usedNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        if (roomAnchors != null && roomAnchors.Count > 0)
        {
            // 先按锚点直接落入房间命名
            foreach (KeyValuePair<string, Vector3> anchor in roomAnchors)
            {
                int id = GetRoomIdAt(anchor.Value);
                if (id >= 0 && _roomById.TryGetValue(id, out RoomThermalRegion room))
                {
                    if (room.roomName.StartsWith("Room_") && usedNames.Add(anchor.Key))
                    {
                        room.roomName = anchor.Key;
                    }
                }
            }

            // 未命中的房间按最近未用锚点匹配
            for (int i = 0; i < _rooms.Count; i++)
            {
                RoomThermalRegion room = _rooms[i];
                if (!room.roomName.StartsWith("Room_"))
                {
                    continue;
                }

                string bestName = null;
                float bestDistSqr = float.MaxValue;
                foreach (KeyValuePair<string, Vector3> anchor in roomAnchors)
                {
                    if (usedNames.Contains(anchor.Key))
                    {
                        continue;
                    }

                    Vector2 diff = new Vector2(room.center.x - anchor.Value.x, room.center.z - anchor.Value.z);
                    if (diff.sqrMagnitude < bestDistSqr)
                    {
                        bestDistSqr = diff.sqrMagnitude;
                        bestName = anchor.Key;
                    }
                }

                if (!string.IsNullOrEmpty(bestName) && bestDistSqr < 16f && usedNames.Add(bestName))
                {
                    room.roomName = bestName;
                }
            }
        }

        // 兜底空间九宫格命名
        for (int i = 0; i < _rooms.Count; i++)
        {
            RoomThermalRegion room = _rooms[i];
            if (!room.roomName.StartsWith("Room_"))
            {
                continue;
            }

            float u = Mathf.InverseLerp(houseBounds.min.x, houseBounds.max.x, room.center.x);
            float v = Mathf.InverseLerp(houseBounds.min.z, houseBounds.max.z, room.center.z);
            string vLabel = v > 0.66f ? "Top" : (v < 0.33f ? "Bottom" : "Middle");
            string hLabel = u < 0.33f ? "Left" : (u > 0.66f ? "Right" : "Middle");
            string candidate = vLabel + hLabel;
            if (usedNames.Add(candidate))
            {
                room.roomName = candidate;
            }
        }
    }


    private void BindWallsToRooms(List<WallThermalSegment> walls)
    {
        if (walls == null)
        {
            return;
        }

        for (int i = 0; i < _rooms.Count; i++)
        {
            _rooms[i].boundaryWalls.Clear();
        }

        float probeOffset = Mathf.Max(_cellSize * 1.25f, 0.35f);

        for (int i = 0; i < walls.Count; i++)
        {
            WallThermalSegment wall = walls[i];
            if (wall == null)
            {
                continue;
            }

            wall.sideARoomIds.Clear();
            wall.sideBRoomIds.Clear();

            Bounds b = wall.worldBounds;
            bool horizontalAlongX = b.size.x >= b.size.z;
            Vector3 c = b.center;

            bool posHasOutdoor;
            bool negHasOutdoor;
            Vector2 normalPos;

            if (horizontalAlongX)
            {
                float halfZ = b.extents.z + probeOffset;
                SampleRoomsAlongSegment(c.x, c.z + halfZ, b.extents.x, true, wall.sideARoomIds, out posHasOutdoor);
                SampleRoomsAlongSegment(c.x, c.z - halfZ, b.extents.x, true, wall.sideBRoomIds, out negHasOutdoor);
                normalPos = new Vector2(0f, 1f);
            }
            else
            {
                float halfX = b.extents.x + probeOffset;
                SampleRoomsAlongSegment(c.x + halfX, c.z, b.extents.z, false, wall.sideARoomIds, out posHasOutdoor);
                SampleRoomsAlongSegment(c.x - halfX, c.z, b.extents.z, false, wall.sideBRoomIds, out negHasOutdoor);
                normalPos = new Vector2(1f, 0f);
            }

            wall.sideARoomId = wall.sideARoomIds.Count > 0 ? wall.sideARoomIds[0] : CELL_OUTDOOR;
            wall.sideBRoomId = wall.sideBRoomIds.Count > 0 ? wall.sideBRoomIds[0] : CELL_OUTDOOR;

            if (posHasOutdoor && wall.sideBRoomIds.Count > 0 && wall.sideARoomIds.Count == 0)
            {
                wall.isExterior = true;
                wall.outwardNormalXZ = normalPos;
            }
            else if (negHasOutdoor && wall.sideARoomIds.Count > 0 && wall.sideBRoomIds.Count == 0)
            {
                wall.isExterior = true;
                wall.outwardNormalXZ = -normalPos;
            }
            else if (wall.sideARoomIds.Count > 0 && wall.sideBRoomIds.Count > 0)
            {
                wall.isExterior = false;
                wall.outwardNormalXZ = normalPos;
            }

            HashSet<int> boundRooms = new HashSet<int>();
            for (int k = 0; k < wall.sideARoomIds.Count; k++)
            {
                int rid = wall.sideARoomIds[k];
                if (boundRooms.Add(rid) && _roomById.TryGetValue(rid, out RoomThermalRegion rA))
                {
                    rA.boundaryWalls.Add(wall);
                }
            }

            for (int k = 0; k < wall.sideBRoomIds.Count; k++)
            {
                int rid = wall.sideBRoomIds[k];
                if (boundRooms.Add(rid) && _roomById.TryGetValue(rid, out RoomThermalRegion rB))
                {
                    rB.boundaryWalls.Add(wall);
                }
            }
        }
    }


    private void SampleRoomsAlongSegment(
        float centerX,
        float centerZ,
        float halfExtent,
        bool varyX,
        List<int> foundRooms,
        out bool touchesOutdoor)
    {
        touchesOutdoor = false;
        float length = halfExtent * 2f;
        int sampleCount = Mathf.Max(3, Mathf.CeilToInt(length / Mathf.Max(0.4f, _cellSize * 2f)) + 1);

        for (int i = 0; i < sampleCount; i++)
        {
            float t = sampleCount == 1 ? 0.5f : (float)i / (sampleCount - 1);
            float offset = Mathf.Lerp(-halfExtent * 0.9f, halfExtent * 0.9f, t);
            float sx = varyX ? centerX + offset : centerX;
            float sz = varyX ? centerZ : centerZ + offset;

            int roomId = GetRoomIdAt(sx, sz);
            if (roomId >= 0)
            {
                if (!foundRooms.Contains(roomId))
                {
                    foundRooms.Add(roomId);
                }
            }
            else if (roomId == CELL_OUTDOOR)
            {
                touchesOutdoor = true;
            }
        }
    }


    private static int Find(int[] parent, int x)
    {
        while (parent[x] != x)
        {
            parent[x] = parent[parent[x]];
            x = parent[x];
        }

        return x;
    }


    private static void Union(int[] parent, bool[] rootIsOutdoor, int a, int b)
    {
        int ra = Find(parent, a);
        int rb = Find(parent, b);
        if (ra == rb)
        {
            return;
        }

        parent[rb] = ra;
        rootIsOutdoor[ra] = rootIsOutdoor[ra] || rootIsOutdoor[rb];
    }
}
