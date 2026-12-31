using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Where a gun's 4 stickers go, worked out from its triangles alone, for <see cref="StickerSpots"/>. Plain arithmetic
/// on arrays and nothing from the scene, so the editor can work out the game's own models before a build (their places
/// then come with the game: Resources/StickerPlaces.txt) and a test program can run it outside the game.
///
/// The gun (in its root's space: +Z forward, +Y up, X to the right) is looked at from its left side, the side the
/// first-person view shows, as a depth map of its triangles: the "side view". The 4 places make a row, like a word:
/// one size, one height, evenly spaced, slot 1 the front one, on a stretch of the Main parts (the receiver or slide)
/// where the surface is flat enough, as large as fits there and near the receiver's middle. Each place is checked
/// against the real triangles, so a sticker never sinks into the gun or floats off it. Only a model where no row fits
/// gets its places one by one. A work limit keeps any model, however big (a skin from another game), from stalling the
/// game for long.
/// </summary>
public static class StickerSearch
{
    public const int Slots = 4;
    public const int Side = 7;                // a sticker's vertices on a side (and the samples on a side of a square)
    public const float Lift = 0.001f;         // a sticker lies this far off the surface, toward the viewer
    const long Budget = 600000;               // work steps per model, at most (a step: about one triangle test or sample)
    const float MaxPoke = 0.0003f;            // the surface may stand out through a sticker this much at most
    const float MaxFloat = 0.0025f;           // and lie this far behind it
    const float MaxBend = 0.0003f;            // a sticker's surface may be this far off flat at most (else it folds),
    const float MaxCurve = 0.0001f;           // or this far off a smooth curve round the gun (a tube): see Squares
    const int CheckSide = 13;                 // points on a side of the surface check
    const int BucketCells = 8;                // the triangles are listed by blocks of 8 x 8 cells of the side view
    const float Gap = 0.15f;                  // between two stickers of a row, in sticker sizes
    static readonly float[] Scales = { 1f, 0.9f, 0.8f, 0.7f, 0.62f };   // sticker sizes tried, largest first

    /// <summary>One part of a gun: its corners in the gun root's space, its triangles (3 corners each), and whether it is
    /// a Main part (the receiver or slide, where stickers go).</summary>
    public struct Part
    {
        public Vector3[] Points;
        public int[] Triangles;
        public bool Main;
    }

    /// <summary>A model's own rules, for one the general ones place badly (StickerSpots keeps them by model): the
    /// stretch along the gun to use (z, metres), a shift of the height, whether every part counts as Main there (a
    /// launcher's wooden heat shield), and the stickers' size (0: from the height of the surface).</summary>
    public sealed class Rules
    {
        public float ZFrom, ZTo, YShift, Size;
        public bool AnyPart;
    }

    // Models the general rules place badly, by model key (StickerSpots.ModelKey: weapon | model | turn | shift).
    static readonly Dictionary<string, Rules> Own = new Dictionary<string, Rules>
    {
        // The RPG: its Main part is the thin tube, far ahead of the first-person camera; the stickers go on the thick
        // wooden heat shield instead (z -0.047 to +0.105, with the slope behind it), the part the camera sees best.
        ["rpg|Models/RPG/model|0.0000,0.0000,0.0000|0.0000,0.0000,0.0000"] = new Rules { ZFrom = -0.07f, ZTo = 0.105f, AnyPart = true, Size = 0.035f },
        // The Web RPG: on its wooden heat shield too, not on the pumpkin warhead (over its carved face).
        ["rpg|Skins/RPG/Web/model|0.0000,180.0000,0.0000|0.0000,0.0000,0.0000"] = new Rules { ZFrom = -0.05f, ZTo = 0.24f, AnyPart = true },
        // The Birthday RPG: on its heat shield (the white part with the sprinkles), as on the plain RPG; its Main part, the
        // striped tube, has the cake on it. Above the shield's middle: it is round and thick, and seen from above, so
        // letters any lower would show only their edges.
        ["rpg|Skins/RPG/Birthday/model|0.0000,0.0000,0.0000|0.0000,0.0000,0.0000"] = new Rules { ZFrom = -0.2f, ZTo = 0.004f, YShift = 0.03f, AnyPart = true, Size = 0.035f },
        // The Halloween M4A1: bones lie across its receiver and a claw and a knuckle on its handguard, so no row of the
        // usual size sits flat anywhere; smaller stickers on the clear stretch between the last bone and the stock.
        ["m4a1|Skins/M4A1/Halloween/model|0.0000,0.0000,0.0000|0.0000,0.0000,0.0000"] = new Rules { ZFrom = -0.03f, ZTo = 0.08f, Size = 0.022f },
    };

    /// <summary>A model's own rules (by its StickerSpots.ModelKey), or null.</summary>
    public static Rules RulesFor(string modelKey) => modelKey != null && Own.TryGetValue(modelKey, out var rules) ? rules : null;

    /// <summary>Tests: told how the search went (each size's stretches, rows tried, checks made).</summary>
    public static Action<string> Trace;

    /// <summary>A model's places: per slot (0 the front one) its middle (z, y) and the gun's x under its 7 x 7 grid.</summary>
    public sealed class Places
    {
        public float Size;                                          // a sticker's side (metres)
        public readonly Vector2[] Centres = new Vector2[Slots];
        public readonly bool[] Found = new bool[Slots];
        public readonly float[][] Surface = new float[Slots][];     // [i * Side + j]: i from the front edge, j from the bottom
        public int Count;
        public bool Row;              // one height, even gaps (else found one by one)
        public bool TooHeavy;         // over the work limit before the search even started
        public bool OutOfWork;        // the search ran out of work steps
        public long Work;
        public int Checks;            // surface checks made (the search's costliest part; logged by tests)
        public int Triangles;

        /// <summary>Where vertex (i, j) of a place's sticker grid is, in the gun root's space, <paramref name="lift"/>
        /// off the surface toward the viewer.</summary>
        public Vector3 Vertex(int slot, int i, int j, float lift)
        {
            float step = Size / (Side - 1);
            return new Vector3(Surface[slot][i * Side + j] - lift, Centres[slot].y - Size / 2f + j * step, Centres[slot].x + Size / 2f - i * step);
        }
    }

    // One size's candidate squares, on a grid over (z, y): a = 0 is the front column, b = 0 the lowest row.
    sealed class Grid
    {
        public float Size, StepZ, StepY, ZFront, YLow;
        public int Na, Nb, Pitch;             // Pitch: columns from one sticker of a row to the next
        public bool[] Valid;                  // [a * Nb + b]: on the gun, no step or bevel under it
        public float[] Flat, Other;           // how far from flat (metres), the share not on a Main part
        public readonly Dictionary<int, bool> Checked = new Dictionary<int, bool>();   // surface check results

        public float Z(int a) => ZFront - a * StepZ;
        public float Y(int b) => YLow + b * StepY;
        public bool Good(int a, int b) => a >= 0 && a < Na && Valid[a * Nb + b] && Other[a * Nb + b] <= 0.1f;
        public List<(int First, int Last)> Runs;
    }

    /// <summary>Finds a model's places. <paramref name="primary"/>: a rifle or launcher (else a pistol or SMG held
    /// like one); <paramref name="rules"/>: the model's own rules, or null.</summary>
    public static Places Find(IList<Part> parts, bool primary, Rules rules = null)
    {
        var view = SideView.Of(parts, rules != null && rules.AnyPart);
        if (view.TooHeavy || view.Nz == 0)
            return new Places { TooHeavy = view.TooHeavy, Work = view.Work, Triangles = view.Triangles };

        // Along the gun: a rifle's places from about a hand's width behind the grip (the first-person view shows no
        // more of it) to the front of its Main parts (no barrel, handguard or warhead unless the model names it Main);
        // a pistol's over its Main parts (the slide).
        float zFrom = primary ? Mathf.Max(-0.12f, view.All.min.z) : view.Main.min.z;
        float zTo = primary ? Mathf.Min(view.All.max.z, view.Main.max.z) : view.Main.max.z;
        if (rules != null)
        {
            zFrom = rules.ZFrom;
            zTo = rules.ZTo;
        }

        // Up and down: the band where the Main surface is inside that stretch (2nd to 98th percentile of its height),
        // not the Main parts' box, which a stock or grip named Main stretches; the row keeps near its middle.
        var heights = view.MainHeights(zFrom, zTo);
        bool noMainSurface = heights.Count == 0;   // none seen in that stretch: the Main parts' box, and its middle
        if (noMainSurface)
        {
            heights.Add(view.Main.min.y);
            heights.Add(view.Main.max.y);
        }
        heights.Sort();
        float yLo = heights[heights.Count / 50], yHi = heights[heights.Count * 49 / 50];
        float yPref = (noMainSurface ? (yLo + yHi) / 2f : heights[heights.Count / 2]) + (rules != null ? rules.YShift : 0f);
        float size = rules != null && rules.Size > 0f ? rules.Size : Mathf.Clamp(0.62f * (yHi - yLo), 0.018f, 0.055f);

        // Where along the gun a row would best be: a rifle's on its receiver, round z 0.05 (the box models' receiver
        // middle, just ahead of the grip: near the first-person camera, between the hands); a pistol's in the middle
        // of its slide; a model with its own rules in the middle of its stretch.
        float zPref = primary && rules == null ? 0.05f : (zFrom + zTo) / 2f;

        // The largest row that fits on a stretch, the stretch nearest zPref first; else places one by one there.
        var grids = new List<Grid>();
        Places best = null;
        foreach (float scale in Scales)
        {
            var grid = Squares(view, scale * size, zFrom, zTo, yLo, yHi, zPref);
            if (grid == null) break;   // out of work steps
            grids.Add(grid);
            foreach (var run in grid.Runs)
                if ((best = RowIn(view, grid, run, yPref, zPref)) != null || view.OutOfWork) break;
            Trace?.Invoke($"size {grid.Size:0.0000}: {grid.Na}x{grid.Nb} squares, runs {string.Join(" ", grid.Runs.ConvertAll(r => $"{grid.Z(r.First) + grid.Size / 2f:+0.000;-0.000}..{grid.Z(r.Last) - grid.Size / 2f:+0.000;-0.000}"))}, checks {grid.Checked.Count}, work {view.Work}, row {(best != null ? "yes" : "no")}");
            if (best != null || view.OutOfWork) break;
        }
        foreach (var grid in grids)
        {
            if ((best != null && best.Count == Slots) || view.OutOfWork) break;
            var one = OneByOne(view, grid, grid.Runs.Count > 0 ? grid.Runs[0] : (0, grid.Na - 1), yPref);
            if (best == null || one.Count > best.Count) best = one;
        }
        best ??= new Places { Size = size };

        // Front to back, and the surface under each place (its sticker's shape).
        var centres = new List<Vector2>();
        for (int slot = 0; slot < Slots; slot++)
            if (best.Found[slot]) centres.Add(best.Centres[slot]);
        centres.Sort((p, q) => q.x.CompareTo(p.x));
        for (int slot = 0; slot < Slots; slot++)
        {
            best.Found[slot] = slot < centres.Count;
            best.Centres[slot] = best.Found[slot] ? centres[slot] : default;
            best.Surface[slot] = best.Found[slot] ? view.SurfaceAt(centres[slot].x, centres[slot].y, best.Size) : null;
        }
        best.Count = centres.Count;
        best.Work = view.Work;
        best.Checks = view.Checks;
        best.OutOfWork = view.OutOfWork;
        best.Triangles = view.Triangles;
        return best;
    }

    // Every square of one size along the stretch, on a grid whose columns divide a row's pitch evenly (so a row's 4
    // squares are grid squares): whether it is on the gun, how flat, how much of it is off the Main parts. Null when
    // out of work steps.
    static Grid Squares(SideView view, float s, float zFrom, float zTo, float yLo, float yHi, float zPref)
    {
        float fine = Mathf.Max(view.Cell, s / 8f), pitch = s * (1f + Gap);
        int perPitch = Mathf.Max(1, Mathf.RoundToInt(pitch / fine));
        var grid = new Grid { Size = s, StepZ = pitch / perPitch, StepY = fine, Pitch = perPitch, ZFront = zTo - s / 2f };
        grid.YLow = Mathf.Max(yLo, view.All.min.y + s / 2f);
        float yTop = Mathf.Min(yHi, view.All.max.y - s / 2f), zBack = zFrom + s / 2f;
        grid.Na = grid.ZFront < zBack - 1e-6f ? 0 : (int)((grid.ZFront - zBack) / grid.StepZ + 1e-4f) + 1;
        grid.Nb = grid.YLow > yTop + 1e-6f ? 0 : (int)((yTop - grid.YLow) / grid.StepY + 1e-4f) + 1;
        grid.Valid = new bool[grid.Na * grid.Nb];
        grid.Flat = new float[grid.Na * grid.Nb];
        grid.Other = new float[grid.Na * grid.Nb];
        var samples = new float[Side * Side];
        for (int a = 0; a < grid.Na; a++)
            for (int b = 0; b < grid.Nb; b++)
            {
                if (!view.Spend(Side * Side)) return null;
                float z = grid.Z(a), y = grid.Y(b);
                if (!view.Samples(z, y, s, samples)) continue;
                view.Spend(Side * Side);
                int k = a * grid.Nb + b;
                grid.Flat[k] = Flatness(samples, s, out float offPlane, out float offCurve);
                // A sticker follows the surface under it, so over a step between two parts or a bevel it would fold,
                // and the fold shows through the letter. It must lie flat, or on a smooth curve round the gun (a tube,
                // a rounded receiver), which it bends round; that is held to far less, as a step or a crease along the
                // gun is partly taken for a curve. On a model whose own rules let every part count (a launcher's tube)
                // it may go anywhere.
                if (offPlane > MaxBend && offCurve > MaxCurve && !view.AnyPart) continue;
                grid.Valid[k] = true;
                grid.Other[k] = view.OtherShare(z, y, s);
            }
        grid.Runs = Runs(grid, zPref);
        return grid;
    }

    // The stretches along the gun where a sticker fits on a Main part (at some height): runs of columns, split where
    // more than a sticker's width has none. The one nearest zPref first (0 when zPref is on it); of two as near, the
    // longer.
    static List<(int First, int Last)> Runs(Grid grid, float zPref)
    {
        var runs = new List<(int First, int Last)>();
        int first = -1, last = -1, maxGap = Mathf.FloorToInt(grid.Size / grid.StepZ + 1e-4f);
        for (int a = 0; a < grid.Na; a++)
        {
            bool on = false;
            for (int b = 0; b < grid.Nb && !on; b++) on = grid.Good(a, b);
            if (!on) continue;
            if (first >= 0 && a - last - 1 > maxGap)
            {
                runs.Add((first, last));
                first = -1;
            }
            if (first < 0) first = a;
            last = a;
        }
        if (first >= 0) runs.Add((first, last));
        float Away((int First, int Last) run) =>
            Mathf.Max(0f, Mathf.Max(zPref - grid.Z(run.First), grid.Z(run.Last) - zPref));
        runs.Sort((p, q) => Away(p) != Away(q) ? Away(p).CompareTo(Away(q)) : (q.Last - q.First).CompareTo(p.Last - p.First));
        return runs;
    }

    // The best row of 4 in a run: every square on a Main part and passing the surface check; the rows centred
    // nearest zPref (as near as the run allows), at the band's middle height, and flattest are tried first. Null when
    // none fits.
    static Places RowIn(SideView view, Grid grid, (int First, int Last) run, float yPref, float zPref)
    {
        int span = (Slots - 1) * grid.Pitch;
        if (run.Last - run.First < span) return null;
        float half = span * grid.StepZ / 2f;   // from the row's middle to its first or last square's middle
        float middle = Mathf.Clamp(zPref, grid.Z(run.Last) + half, grid.Z(run.First) - half);
        var rows = new List<(float Score, int A, int B)>();
        for (int a = run.First; a + span <= run.Last; a++)
            for (int b = 0; b < grid.Nb; b++)
            {
                float flat = 0f;
                int k = 0;
                for (; k < Slots && grid.Good(a + k * grid.Pitch, b); k++) flat += grid.Flat[(a + k * grid.Pitch) * grid.Nb + b];
                if (k < Slots) continue;
                float centre = grid.Z(a) - span * grid.StepZ / 2f;
                rows.Add((Mathf.Abs(centre - middle) + 0.6f * Mathf.Abs(grid.Y(b) - yPref) + flat, a, b));   // flat: 4 x the mean
            }
        rows.Sort((p, q) => p.Score != q.Score ? p.Score.CompareTo(q.Score) : p.A != q.A ? p.A.CompareTo(q.A) : p.B.CompareTo(q.B));
        foreach (var row in rows)
        {
            int k = 0;
            for (; k < Slots; k++)
            {
                bool? fits = Check(view, grid, row.A + k * grid.Pitch, row.B);
                if (fits == null) return null;   // out of work steps
                if (!fits.Value) break;
            }
            if (k < Slots) continue;
            var places = new Places { Size = grid.Size, Row = true, Count = Slots };
            for (k = 0; k < Slots; k++)
            {
                places.Centres[k] = new Vector2(grid.Z(row.A + k * grid.Pitch), grid.Y(row.B));
                places.Found[k] = true;
            }
            return places;
        }
        return null;
    }

    // The surface check of a grid square, once (squares come up again in other rows). Null when out of work steps.
    static bool? Check(SideView view, Grid grid, int a, int b)
    {
        int k = a * grid.Nb + b;
        if (grid.Checked.TryGetValue(k, out bool fits)) return fits;
        if (!view.Near(grid.Z(a), grid.Y(b), grid.Size)) return null;
        fits = view.Fits(grid.Z(a), grid.Y(b), grid.Size);
        grid.Checked[k] = fits;
        return fits;
    }

    // No row fits anywhere: the places one by one in a run, each at its own height. Slot k aims at its quarter of the
    // run (0 = the front); the squares nearest the aim, the middle height, the flattest and on Main parts come first;
    // the first that does not overlap a place already taken and passes the surface check is taken.
    static Places OneByOne(SideView view, Grid grid, (int First, int Last) run, float yPref)
    {
        float s = grid.Size;
        var places = new Places { Size = s };
        var squares = new List<int>();
        var mainOnly = new List<int>();
        for (int a = Mathf.Max(0, run.First); a <= run.Last; a++)
            for (int b = 0; b < grid.Nb; b++)
            {
                int k = a * grid.Nb + b;
                if (!grid.Valid[k]) continue;
                squares.Add(k);
                if (grid.Other[k] <= 0.1f) mainOnly.Add(k);
            }
        if (mainOnly.Count >= Slots) squares = mainOnly;   // squares all on Main parts first (when there are 4)
        if (squares.Count == 0) return places;

        float zl = float.MaxValue, zh = float.MinValue;
        foreach (int k in squares)
        {
            zl = Mathf.Min(zl, grid.Z(k / grid.Nb) - s / 2f);
            zh = Mathf.Max(zh, grid.Z(k / grid.Nb) + s / 2f);
        }
        var scores = new float[squares.Count];
        var order = new int[squares.Count];
        for (int slot = 0; slot < Slots; slot++)
        {
            float aim = zh - s / 2f - (slot + 0.5f) * (zh - zl - s) / Slots;
            for (int i = 0; i < squares.Count; i++)
            {
                int k = squares[i];
                scores[i] = Mathf.Abs(grid.Z(k / grid.Nb) - aim) + 0.6f * Mathf.Abs(grid.Y(k % grid.Nb) - yPref) + 4f * grid.Flat[k] + 0.08f * grid.Other[k];
                order[i] = i;
            }
            Array.Sort(order, (p, r) => scores[p] != scores[r] ? scores[p].CompareTo(scores[r]) : p.CompareTo(r));
            foreach (int i in order)
            {
                int a = squares[i] / grid.Nb, b = squares[i] % grid.Nb;
                if (Overlaps(places, grid.Z(a), grid.Y(b), s)) continue;
                bool? fits = Check(view, grid, a, b);
                if (fits == null) return places;   // out of work steps
                if (!fits.Value) continue;
                places.Centres[slot] = new Vector2(grid.Z(a), grid.Y(b));
                places.Found[slot] = true;
                places.Count++;
                break;
            }
        }
        return places;
    }

    static bool Overlaps(Places places, float z, float y, float s)
    {
        for (int slot = 0; slot < Slots; slot++)
            if (places.Found[slot] && Mathf.Abs(places.Centres[slot].x - z) < 1.08f * s && Mathf.Abs(places.Centres[slot].y - y) < 1.08f * s)
                return true;
        return false;
    }

    // How far a square's 7x7 samples are from their best flat plane: root mean square (metres; rows are ranked by it)
    // and, offPlane, the farthest one; and offCurve, the farthest from the best surface that may also curve round the
    // gun, up and down only (x = a + b z + c y + d y^2: a tube along the gun, a rounded receiver).
    static float Flatness(float[] samples, float s, out float offPlane, out float offCurve)
    {
        float step = s / (Side - 1);
        double mean = 0, szz = 0, bz = 0, by = 0, suu = 0, bu = 0;
        for (int i = 0; i < Side; i++)
            for (int j = 0; j < Side; j++)
            {
                // u: py^2 less its mean over the rows (4 steps^2), so 1, pz, py and u are independent on this grid.
                double pz = (3 - i) * step, py = (j - 3) * step, u = py * py - 4.0 * step * step, v = samples[i * Side + j];
                mean += v;
                szz += pz * pz;
                bz += pz * v;
                by += py * v;
                suu += u * u;
                bu += u * v;
            }
        mean /= Side * Side;
        double slopeZ = bz / szz, slopeY = by / szz, curve = bu / suu, sum = 0, farPlane = 0, farCurve = 0;
        for (int i = 0; i < Side; i++)
            for (int j = 0; j < Side; j++)
            {
                double py = (j - 3) * step;
                double r = samples[i * Side + j] - mean - slopeZ * (3 - i) * step - slopeY * py;   // off the plane
                sum += r * r;
                farPlane = Math.Max(farPlane, Math.Abs(r));
                farCurve = Math.Max(farCurve, Math.Abs(r - curve * (py * py - 4.0 * step * step)));   // off the curve
            }
        offPlane = (float)farPlane;
        offCurve = (float)farCurve;
        return (float)Math.Sqrt(sum / (Side * Side));
    }

    // ----------------------------------------------------------------- the side view

    // The gun seen from its left side: on a grid of points over (z, y), the x of the outermost surface there (the
    // smallest x: the left side) and whether that surface belongs to a Main part. The triangles stay too, listed by
    // blocks of the grid, for the surface check's closer look.
    sealed class SideView
    {
        public Bounds All, Main;            // every part's corners; the Main parts' (every part's when none is Main)
        public float Cell;                  // grid step (metres)
        public int Nz, Ny, Triangles;
        public float[] X;                   // [i * Ny + j]; +infinity where the gun is not
        public bool[] IsMain;
        public bool TooHeavy;               // over the work budget before it even started
        public bool AnyPart;                // the model's own rules let every part count (and stickers bend round it)
        public long Work;                   // work steps spent of the budget
        public int Checks;                  // surface checks made (Fits)
        public bool OutOfWork => Work > Budget;

        float[] corners;                    // per triangle 9 numbers: z, y, x of each corner
        int bucketsZ, bucketsY;
        int[] blockStart, blockList;        // each block's triangles: blockList[blockStart[k] .. blockStart[k + 1] - 1]
        int[] stamps;                       // a triangle already gathered for this square (see Near)
        int stamp;
        readonly List<int> near = new List<int>();
        readonly float[] decal = new float[Side * Side];
        readonly float[] surface = new float[CheckSide * CheckSide];

        public bool Spend(long steps)
        {
            Work += steps;
            return Work <= Budget;
        }

        public static SideView Of(IList<Part> parts, bool anyPart)
        {
            var view = new SideView { AnyPart = anyPart };
            bool anyMain = false;
            foreach (var part in parts) anyMain |= part.Main;
            bool allMain = anyPart || !anyMain;   // a model without Main parts: all of it counts
            view.Measure(parts, allMain);
            if (view.Nz == 0) return view;

            // The work budget: 1 a triangle and 1 for each grid point under it. Over it, the model gets no places.
            int count = 0;
            foreach (var part in parts)
                for (int t = 0; t + 2 < part.Triangles.Length; t += 3)
                {
                    if (!Corners(part, t, out var a, out var b, out var c)) continue;
                    count++;
                    view.CellRange(Min3(a.z, b.z, c.z), Max3(a.z, b.z, c.z), view.All.min.z, view.Nz, out int i0, out int i1);
                    view.CellRange(Min3(a.y, b.y, c.y), Max3(a.y, b.y, c.y), view.All.min.y, view.Ny, out int j0, out int j1);
                    view.Work += 1 + (long)Mathf.Max(0, i1 - i0 + 1) * Mathf.Max(0, j1 - j0 + 1);
                    if (!view.OutOfWork) continue;
                    view.TooHeavy = true;
                    view.Triangles = 0;
                    foreach (var p in parts) view.Triangles += p.Triangles.Length / 3;
                    return view;
                }

            view.corners = new float[count * 9];
            foreach (var part in parts)
                for (int t = 0; t + 2 < part.Triangles.Length; t += 3)
                {
                    if (!Corners(part, t, out var a, out var b, out var c)) continue;
                    int o = view.Triangles * 9;
                    view.corners[o] = a.z; view.corners[o + 1] = a.y; view.corners[o + 2] = a.x;
                    view.corners[o + 3] = b.z; view.corners[o + 4] = b.y; view.corners[o + 5] = b.x;
                    view.corners[o + 6] = c.z; view.corners[o + 7] = c.y; view.corners[o + 8] = c.x;
                    view.Fill(view.Triangles, part.Main || allMain);
                    view.Triangles++;
                }
            view.ListByBlocks();
            view.stamps = new int[view.Triangles];
            return view;
        }

        static bool Corners(Part part, int t, out Vector3 a, out Vector3 b, out Vector3 c)
        {
            a = b = c = default;
            int ia = part.Triangles[t], ib = part.Triangles[t + 1], ic = part.Triangles[t + 2], n = part.Points.Length;
            if (ia < 0 || ib < 0 || ic < 0 || ia >= n || ib >= n || ic >= n) return false;
            a = part.Points[ia];
            b = part.Points[ib];
            c = part.Points[ic];
            return true;
        }

        // The boxes, and a grid of at most 161 x 121 points over (z, y): about 6-8 mm apart on a rifle, 1.3-1.6 mm on
        // a pistol.
        void Measure(IList<Part> parts, bool allMain)
        {
            bool first = true, firstMain = true;
            foreach (var part in parts)
                foreach (var p in part.Points)
                {
                    if (first) All = new Bounds(p, Vector3.zero);
                    else All.Encapsulate(p);
                    first = false;
                    if (!part.Main && !allMain) continue;
                    if (firstMain) Main = new Bounds(p, Vector3.zero);
                    else Main.Encapsulate(p);
                    firstMain = false;
                }
            if (first) return;   // nothing to look at
            Vector3 size = All.size;
            Cell = Max3(size.z / 160f, size.y / 120f, 0.0012f);
            Nz = (int)(size.z / Cell) + 1;
            Ny = (int)(size.y / Cell) + 1;
            X = new float[Nz * Ny];
            for (int i = 0; i < X.Length; i++) X[i] = float.PositiveInfinity;
            IsMain = new bool[Nz * Ny];
            bucketsZ = (Nz + BucketCells - 1) / BucketCells;
            bucketsY = (Ny + BucketCells - 1) / BucketCells;
        }

        // The grid points from lo to hi (inclusive) along one axis.
        void CellRange(float lo, float hi, float origin, int count, out int from, out int to)
        {
            from = Mathf.Max(0, Mathf.CeilToInt((lo - origin) / Cell - 1e-6f));
            to = Mathf.Min(count - 1, Mathf.FloorToInt((hi - origin) / Cell + 1e-6f));
        }

        // A triangle on the grid: at every grid point it covers, the smaller x wins (the outer surface seen from the
        // left), whichever way the triangle faces.
        void Fill(int t, bool main)
        {
            int o = t * 9;
            double z0 = corners[o], y0 = corners[o + 1], x0 = corners[o + 2];
            double z1 = corners[o + 3], y1 = corners[o + 4], x1 = corners[o + 5];
            double z2 = corners[o + 6], y2 = corners[o + 7], x2 = corners[o + 8];
            double area = (z1 - z0) * (y2 - y0) - (z2 - z0) * (y1 - y0);
            if (Math.Abs(area) < 1e-12) return;   // seen edge on
            CellRange((float)Math.Min(z0, Math.Min(z1, z2)), (float)Math.Max(z0, Math.Max(z1, z2)), All.min.z, Nz, out int i0, out int i1);
            CellRange((float)Math.Min(y0, Math.Min(y1, y2)), (float)Math.Max(y0, Math.Max(y1, y2)), All.min.y, Ny, out int j0, out int j1);
            for (int i = i0; i <= i1; i++)
            {
                double z = All.min.z + i * Cell;
                for (int j = j0; j <= j1; j++)
                {
                    double y = All.min.y + j * Cell;
                    double l1 = ((z - z0) * (y2 - y0) - (z2 - z0) * (y - y0)) / area;
                    double l2 = ((z1 - z0) * (y - y0) - (z - z0) * (y1 - y0)) / area;
                    double l0 = 1.0 - l1 - l2;
                    if (l0 < -1e-4 || l1 < -1e-4 || l2 < -1e-4) continue;   // a little over the edges: no cracks between triangles
                    float x = (float)(l0 * x0 + l1 * x1 + l2 * x2);
                    int cell = i * Ny + j;
                    if (x < X[cell])
                    {
                        X[cell] = x;
                        IsMain[cell] = main;
                    }
                }
            }
        }

        // Lists every triangle in each block of the grid its (z, y) box touches (counted first, then filled in).
        void ListByBlocks()
        {
            blockStart = new int[bucketsZ * bucketsY + 1];
            for (int pass = 0; pass < 2; pass++)
            {
                int[] next = pass == 1 ? (int[])blockStart.Clone() : null;
                if (pass == 1) blockList = new int[blockStart[blockStart.Length - 1]];
                for (int t = 0; t < Triangles; t++)
                {
                    BoxOf(t, out float zMin, out float zMax, out float yMin, out float yMax);
                    BlockRange(zMin, zMax, yMin, yMax, out int bz0, out int bz1, out int by0, out int by1);
                    for (int bz = bz0; bz <= bz1; bz++)
                        for (int by = by0; by <= by1; by++)
                        {
                            int block = bz * bucketsY + by;
                            if (pass == 0) blockStart[block + 1]++;
                            else blockList[next[block]++] = t;
                        }
                }
                if (pass == 0)
                    for (int k = 1; k < blockStart.Length; k++) blockStart[k] += blockStart[k - 1];
            }
        }

        void BoxOf(int t, out float zMin, out float zMax, out float yMin, out float yMax)
        {
            int o = t * 9;
            zMin = Min3(corners[o], corners[o + 3], corners[o + 6]);
            zMax = Max3(corners[o], corners[o + 3], corners[o + 6]);
            yMin = Min3(corners[o + 1], corners[o + 4], corners[o + 7]);
            yMax = Max3(corners[o + 1], corners[o + 4], corners[o + 7]);
        }

        void BlockRange(float zMin, float zMax, float yMin, float yMax, out int bz0, out int bz1, out int by0, out int by1)
        {
            float span = Cell * BucketCells;
            bz0 = Mathf.Clamp(Mathf.FloorToInt((zMin - All.min.z) / span), 0, bucketsZ - 1);
            bz1 = Mathf.Clamp(Mathf.FloorToInt((zMax - All.min.z) / span), 0, bucketsZ - 1);
            by0 = Mathf.Clamp(Mathf.FloorToInt((yMin - All.min.y) / span), 0, bucketsY - 1);
            by1 = Mathf.Clamp(Mathf.FloorToInt((yMax - All.min.y) / span), 0, bucketsY - 1);
        }

        /// <summary>The heights of the grid points on a Main surface between zFrom and zTo.</summary>
        public List<float> MainHeights(float zFrom, float zTo)
        {
            var heights = new List<float>();
            for (int i = 0; i < Nz; i++)
            {
                float z = All.min.z + i * Cell;
                if (z < zFrom || z > zTo) continue;
                for (int j = 0; j < Ny; j++)
                    if (IsMain[i * Ny + j]) heights.Add(All.min.y + j * Cell);
            }
            Work += (long)Nz * Ny;
            return heights;
        }

        /// <summary>The outer surface's x at (z, y), between the 4 grid points round it; false off the gun or next to
        /// its edge (where one of them misses it).</summary>
        public bool TrySample(float z, float y, out float x)
        {
            x = 0f;
            float fz = (z - All.min.z) / Cell, fy = (y - All.min.y) / Cell;
            int i = Mathf.FloorToInt(fz), j = Mathf.FloorToInt(fy);
            if (i < 0 || j < 0 || i + 1 >= Nz || j + 1 >= Ny) return false;
            int k = i * Ny + j;
            float a = X[k], b = X[k + Ny], c = X[k + 1], d = X[k + Ny + 1];
            if (float.IsInfinity(a) || float.IsInfinity(b) || float.IsInfinity(c) || float.IsInfinity(d)) return false;
            float u = fz - i, v = fy - j;
            x = (a * (1f - u) + b * u) * (1f - v) + (c * (1f - u) + d * u) * v;
            return true;
        }

        /// <summary>The 7x7 samples of a square (front to back, then bottom to top). False when one is off the gun, or
        /// when the surface between two neighbours is steeper than 45 degrees (an edge, a step between parts).</summary>
        public bool Samples(float zc, float yc, float s, float[] samples)
        {
            float step = s / (Side - 1);
            for (int i = 0; i < Side; i++)
                for (int j = 0; j < Side; j++)
                    if (!TrySample(zc + s / 2f - i * step, yc - s / 2f + j * step, out samples[i * Side + j])) return false;
            for (int i = 0; i < Side; i++)
                for (int j = 0; j < Side; j++)
                {
                    float h = samples[i * Side + j];
                    if (i < Side - 1 && Mathf.Abs(samples[(i + 1) * Side + j] - h) > step) return false;
                    if (j < Side - 1 && Mathf.Abs(samples[i * Side + j + 1] - h) > step) return false;
                }
            return true;
        }

        /// <summary>The gun's x under a place's 7x7 grid (a place's squares are all on the gun).</summary>
        public float[] SurfaceAt(float zc, float yc, float s)
        {
            var samples = new float[Side * Side];
            float step = s / (Side - 1);
            for (int i = 0; i < Side; i++)
                for (int j = 0; j < Side; j++)
                    TrySample(zc + s / 2f - i * step, yc - s / 2f + j * step, out samples[i * Side + j]);
            return samples;
        }

        /// <summary>The share of a square's 7x7 samples whose surface is not a Main part's.</summary>
        public float OtherShare(float zc, float yc, float s)
        {
            float step = s / (Side - 1);
            int other = 0;
            for (int i = 0; i < Side; i++)
            {
                int ci = Mathf.Clamp(Mathf.RoundToInt((zc + s / 2f - i * step - All.min.z) / Cell), 0, Nz - 1);
                for (int j = 0; j < Side; j++)
                {
                    int cj = Mathf.Clamp(Mathf.RoundToInt((yc - s / 2f + j * step - All.min.y) / Cell), 0, Ny - 1);
                    if (!IsMain[ci * Ny + cj]) other++;
                }
            }
            return other / (float)(Side * Side);
        }

        /// <summary>The triangles whose (z, y) box overlaps a square, for <see cref="Fits"/>. False when that (with the
        /// check it is for) would go over the work budget.</summary>
        public bool Near(float zc, float yc, float s)
        {
            near.Clear();
            float zMin = zc - s / 2f, zMax = zc + s / 2f, yMin = yc - s / 2f, yMax = yc + s / 2f;
            BlockRange(zMin, zMax, yMin, yMax, out int bz0, out int bz1, out int by0, out int by1);
            if (++stamp == int.MaxValue)
            {
                Array.Clear(stamps, 0, stamps.Length);
                stamp = 1;
            }
            long visited = 0;
            for (int bz = bz0; bz <= bz1; bz++)
                for (int by = by0; by <= by1; by++)
                {
                    int block = bz * bucketsY + by, end = blockStart[block + 1];
                    visited += end - blockStart[block];
                    for (int n = blockStart[block]; n < end; n++)
                    {
                        int t = blockList[n];
                        if (stamps[t] == stamp) continue;
                        stamps[t] = stamp;
                        BoxOf(t, out float tz0, out float tz1, out float ty0, out float ty1);
                        if (tz0 <= zMax && tz1 >= zMin && ty0 <= yMax && ty1 >= yMin) near.Add(t);
                    }
                }
            // The check visits each near triangle's corners and box, and 13 x 13 points.
            return Spend(visited) && Spend(4L * near.Count + CheckSide * CheckSide);
        }

        /// <summary>
        /// The surface check, on the triangles <see cref="Near"/> gathered: whether a sticker over this square lies on
        /// the real surface. The side view's points can be 6-8 mm apart on a rifle, so smaller steps and bumps get past
        /// its 45-degree test. The sticker's own surface (the 7x7 grid Lift off the side view, cut into triangles as its
        /// mesh is) is compared with the triangles near it: at their corners inside the square, nothing may stand out
        /// through it by more than MaxPoke (a corner hidden behind another part lies lower still, so it cannot spoil a
        /// good place); and at 13 x 13 points the outermost surface must be there, under it by MaxFloat at most.
        /// </summary>
        public bool Fits(float zc, float yc, float s)
        {
            Checks++;
            float step = s / (Side - 1), half = s / 2f;
            for (int i = 0; i < Side; i++)
                for (int j = 0; j < Side; j++)
                {
                    TrySample(zc + half - i * step, yc - half + j * step, out float x);
                    decal[i * Side + j] = x - StickerSearch.Lift;
                }

            float poke = 0f, gap = 0f;
            foreach (int t in near)
            {
                int o = t * 9;
                for (int k = 0; k < 3; k++)
                {
                    float z = corners[o + 3 * k], y = corners[o + 3 * k + 1], x = corners[o + 3 * k + 2];
                    if (Mathf.Abs(z - zc) <= half && Mathf.Abs(y - yc) <= half) poke = Mathf.Max(poke, DecalX(zc, yc, s, z, y) - x);
                }
            }
            if (poke > MaxPoke) return false;

            // The outermost surface at each of the 13 x 13 points (the side view's fill, on a small grid).
            for (int p = 0; p < surface.Length; p++) surface[p] = float.PositiveInfinity;
            float pitch = s / (CheckSide - 1);
            long tested = 0;
            foreach (int t in near)
            {
                int o = t * 9;
                double z0 = corners[o], y0 = corners[o + 1], x0 = corners[o + 2];
                double z1 = corners[o + 3], y1 = corners[o + 4], x1 = corners[o + 5];
                double z2 = corners[o + 6], y2 = corners[o + 7], x2 = corners[o + 8];
                double area = (z1 - z0) * (y2 - y0) - (z2 - z0) * (y1 - y0);
                if (Math.Abs(area) < 1e-12) continue;
                // Point (a, b) is at z = zc + half - a * pitch, y = yc - half + b * pitch.
                int a0 = Mathf.Max(0, Mathf.CeilToInt((float)((zc + half - Math.Max(z0, Math.Max(z1, z2))) / pitch) - 1e-6f));
                int a1 = Mathf.Min(CheckSide - 1, Mathf.FloorToInt((float)((zc + half - Math.Min(z0, Math.Min(z1, z2))) / pitch) + 1e-6f));
                int b0 = Mathf.Max(0, Mathf.CeilToInt((float)((Math.Min(y0, Math.Min(y1, y2)) - (yc - half)) / pitch) - 1e-6f));
                int b1 = Mathf.Min(CheckSide - 1, Mathf.FloorToInt((float)((Math.Max(y0, Math.Max(y1, y2)) - (yc - half)) / pitch) + 1e-6f));
                for (int a = a0; a <= a1; a++)
                {
                    double z = zc + half - a * pitch;
                    for (int b = b0; b <= b1; b++)
                    {
                        tested++;
                        double y = yc - half + b * pitch;
                        double l1 = ((z - z0) * (y2 - y0) - (z2 - z0) * (y - y0)) / area;
                        double l2 = ((z1 - z0) * (y - y0) - (z - z0) * (y1 - y0)) / area;
                        double l0 = 1.0 - l1 - l2;
                        if (l0 < -1e-6 || l1 < -1e-6 || l2 < -1e-6) continue;
                        float x = (float)(l0 * x0 + l1 * x1 + l2 * x2);
                        if (x < surface[a * CheckSide + b]) surface[a * CheckSide + b] = x;
                    }
                }
            }
            Work += tested;
            for (int a = 0; a < CheckSide; a++)
                for (int b = 0; b < CheckSide; b++)
                {
                    float x = surface[a * CheckSide + b];
                    if (float.IsInfinity(x)) return false;   // a hole or an edge under the sticker
                    float d = DecalX(zc, yc, s, zc + half - a * pitch, yc - half + b * pitch);
                    poke = Mathf.Max(poke, d - x);
                    gap = Mathf.Max(gap, x - d);
                }
            return poke <= MaxPoke && gap <= MaxFloat;
        }

        // The sticker's surface (see Fits) at (z, y): the triangle of its grid's quad that holds the point.
        float DecalX(float zc, float yc, float s, float z, float y)
        {
            float step = s / (Side - 1);
            float fa = (zc + s / 2f - z) / step, fb = (y - (yc - s / 2f)) / step;
            int i = Mathf.Clamp((int)fa, 0, Side - 2), j = Mathf.Clamp((int)fb, 0, Side - 2);
            float u = fa - i, v = fb - j;
            float bl = decal[i * Side + j], tl = decal[i * Side + j + 1], tr = decal[(i + 1) * Side + j + 1], br = decal[(i + 1) * Side + j];
            return v >= u ? bl + v * (tl - bl) + u * (tr - tl) : bl + u * (br - bl) + v * (tr - br);
        }
    }

    static float Min3(float a, float b, float c) => a < b ? (a < c ? a : c) : (b < c ? b : c);

    static float Max3(float a, float b, float c) => a > b ? (a > c ? a : c) : (b > c ? b : c);
}
