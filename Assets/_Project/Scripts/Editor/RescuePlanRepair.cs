using System;
using System.Collections.Generic;
using System.Linq;
using FloorPlan3D;
using UnityEngine;

namespace CQB.Editor
{
    internal static class RescuePlanRepair
    {
        internal const float MinimumWidth = 0.80f;
        internal const float AutomaticLimit = 0.10f;

        internal static Vector3 Axis(float angle) => Quaternion.Euler(0, angle, 0) * Vector3.right;

        internal static bool Contains(Room room, Vector3 point) =>
            Inside(room.polygon, point) && !(room.holes?.Any(h => Inside(h.points, point)) ?? false);

        static bool Inside(Vec2[] polygon, Vector3 p)
        {
            if (polygon == null || polygon.Length < 3) return false;
            bool inside = false;
            for (int i = 0, j = polygon.Length - 1; i < polygon.Length; j = i++)
            {
                var a = polygon[i];
                var b = polygon[j];
                if ((a.z > p.z) != (b.z > p.z) && p.x < (b.x - a.x) * (p.z - a.z) / (b.z - a.z) + a.x)
                    inside = !inside;
            }
            return inside;
        }

        internal static Room[] Rooms(FloorPlanScene plan) =>
            plan.rooms.Where(r => r.classId != 1 && r.className != "Outdoor").ToArray();

        internal static Room Side(Room[] rooms, Opening door, int side)
        {
            var normal = Vector3.Cross(Vector3.up, Axis(door.rotationY));
            var point = door.center.ToVector3() + normal * side * (door.depth * 0.5f + 0.24f);
            return rooms.FirstOrDefault(r => Contains(r, point));
        }

        internal static void Validate(FloorPlanScene plan)
        {
            if (plan?.rooms == null || plan.walls == null || plan.openings == null || plan.bounds?.size == null ||
                plan.rooms.Length == 0 || plan.walls.Length == 0 || plan.bounds.size.x <= 0 || plan.bounds.size.z <= 0 ||
                plan.bounds.size.x > 60 || plan.bounds.size.z > 60)
                throw new InvalidOperationException("Oda, duvar veya plan ölçüleri geçersiz.");
            if (plan.openings.Any(o => o?.center == null || !float.IsFinite(o.width) || o.width <= 0 ||
                o.depth <= 0 || o.height <= 0 || string.IsNullOrEmpty(o.id)) ||
                plan.openings.Select(o => o.id).Distinct().Count() != plan.openings.Length)
                throw new InvalidOperationException("Açıklık ölçüleri veya kimlikleri geçersiz.");
            if (plan.walls.Any(w => w?.center == null || w.length <= 0 || w.thickness <= 0 || w.height <= 0))
                throw new InvalidOperationException("Duvar ölçüleri geçersiz.");
        }

        internal static void Widen(FloorPlanScene plan, Opening door, float width, bool confirmed)
        {
            float increase = width - door.width;
            if (increase <= 0 || !float.IsFinite(width)) return;
            if (increase > AutomaticLimit + 0.00001f && !confirmed)
                throw new InvalidOperationException(door.id + " için genişletme onayı gerekli.");
            var original = door.center;
            var axis = Axis(door.rotationY);
            // Preserve the existing jamb on the corner side if a symmetric cut is blocked.
            foreach (float shift in new[] { 0f, -increase / 2f, increase / 2f })
            {
                door.center = Point(original.ToVector3() + axis * shift);
                try
                {
                    Cut(plan, door, width);
                    return;
                }
                catch (InvalidOperationException)
                {
                    door.center = original;
                    if (shift > 0f) throw;
                }
            }
        }

        internal static void AddDoor(FloorPlanScene plan, Wall wall, bool confirmed)
        {
            if (!confirmed) throw new InvalidOperationException("Yeni kapı için onay gerekli.");
            if (wall.kind != "wall" || wall.length < 1.2f || wall.height < 2.1f)
                throw new InvalidOperationException("Duvar yeni kapı için uygun değil.");
            var door = new Opening { id = "door-" + wall.id, kind = "door", hostWallId = wall.id,
                center = wall.center, depth = wall.thickness, height = 2.1f, rotationY = wall.rotationY };
            if (plan.openings.Any(o => o.id == door.id)) throw new InvalidOperationException("Kapı zaten var.");
            Cut(plan, door, 0.9f);
            plan.openings = plan.openings.Append(door).ToArray();
        }

        static void Cut(FloorPlanScene plan, Opening door, float width)
        {
            var axis = Axis(door.rotationY);
            var normal = Vector3.Cross(Vector3.up, axis);
            var center = door.center.ToVector3();
            float half = width / 2f;
            foreach (var other in plan.openings)
            {
                if (other == door) continue;
                var delta = other.center.ToVector3() - center;
                if (Mathf.Abs(Vector3.Dot(delta, normal)) < (door.depth + other.depth) / 2f &&
                    Mathf.Abs(Vector3.Dot(delta, axis)) < half + other.width / 2f + 0.05f)
                    throw new InvalidOperationException(door.id + " başka bir açıklıkla çakışıyor.");
            }
            var walls = new List<Wall>();
            foreach (var wall in plan.walls)
            {
                var delta = wall.center.ToVector3() - center;
                var wallAxis = Axis(wall.rotationY);
                float alignment = Mathf.Abs(Vector3.Dot(axis, wallAxis));
                float offset = Vector3.Dot(delta, axis);
                float extent = (alignment * wall.length + (1f - alignment) * wall.thickness) / 2f;
                float depth = (alignment * wall.thickness + (1f - alignment) * wall.length) / 2f;
                if (Mathf.Abs(Vector3.Dot(delta, normal)) >= depth + door.depth / 2f - 0.001f ||
                    Mathf.Abs(offset) >= extent + half - 0.001f)
                {
                    walls.Add(wall);
                    continue;
                }
                if (alignment < 0.999f || wall.kind != "wall")
                    throw new InvalidOperationException(door.id + " duvar köşesine veya korkuluğa denk geliyor.");
                // Project the cut onto the wall axis and retain the two outer intervals.
                float start = offset - wall.length / 2f;
                float end = offset + wall.length / 2f;
                Keep(walls, wall, axis, center, start, -half, "-a");
                Keep(walls, wall, axis, center, half, end, "-b");
            }
            plan.walls = walls.ToArray();
            door.width = width;
            door.polygon = Rectangle(center, axis, width, door.depth);
            if (plan.stats != null)
            {
                plan.stats.wallCount = plan.walls.Count(w => w.kind == "wall");
                plan.stats.doorCount = plan.openings.Count(o => o.kind == "door") + (plan.openings.Contains(door) ? 0 : 1);
            }
        }

        static void Keep(List<Wall> result, Wall original, Vector3 axis, Vector3 center, float start, float end, string suffix)
        {
            float length = end - start;
            if (length <= 0.001f) return;
            if (length < 0.05f) throw new InvalidOperationException(original.id + " için kalan duvar parçası çok kısa.");
            var wall = JsonUtility.FromJson<Wall>(JsonUtility.ToJson(original));
            var middle = center + axis * ((start + end) / 2f);
            middle += Vector3.ProjectOnPlane(original.center.ToVector3() - middle, axis);
            wall.id += suffix;
            wall.center = Point(middle);
            wall.length = length;
            wall.start = Point(middle - axis * length / 2f);
            wall.end = Point(middle + axis * length / 2f);
            wall.polygon = Rectangle(middle, axis, length, original.thickness);
            result.Add(wall);
        }

        static Vec2 Point(Vector3 p) => new Vec2 { x = p.x, z = p.z };

        static Vec2[] Rectangle(Vector3 center, Vector3 axis, float width, float depth)
        {
            var a = axis * (width / 2f);
            var b = Vector3.Cross(Vector3.up, axis) * (depth / 2f);
            return new[] { Point(center - a - b), Point(center + a - b), Point(center + a + b), Point(center - a + b) };
        }
    }
}
