using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using Model;
using Model.AI;
using Track;
using Track.Search;
using UnityEngine;

namespace TrackChart
{
    internal struct Sample
    {
        public float D;          // metres from the head end; negative = under/behind the train
        public float Elev;       // metres
        public float Grade;      // percent, + = climbing in the direction of travel (smoothed)
        public float Curve;      // degrees of curve (per 100 ft chord), 0 = straight
        public int LimitMph;
        public bool EndOfTrack;  // the track stops here
    }

    // Walks the track the selected engine's train will take, from behind the rear car to a couple of
    // miles past the head end, and records the elevation, grade, curvature and speed limit along it.
    // With a waypoint set, that's the Auto Engineer's planned route (it resets switches on the way);
    // otherwise it follows the switches as they're set now. Read-only.
    internal sealed class Surveyor : MonoBehaviour
    {
        internal const float Spacing = 20f;   // metres between samples

        internal readonly List<Sample> Samples = new List<Sample>();
        internal float TrainLength;
        internal string LocoName;
        internal bool Active;
        internal float SpeedMph;
        internal bool Reversing;              // moving toward the engine's rear

        private float _next;
        private string _locoId;
        private Car.End _direction = Car.End.F;
        private readonly List<Vector3> _pos = new List<Vector3>();
        private readonly List<float> _dist = new List<float>();
        private readonly List<int> _limit = new List<int>();

        private void Update()
        {
            if (!Settings.Current.Visible || Time.unscaledTime < _next)
                return;
            _next = Time.unscaledTime + 0.5f;
            try
            {
                Survey();
            }
            catch (Exception e)
            {
                Active = false;
                ModEntry.Log?.Error("TrackChart: " + e);
                _next = Time.unscaledTime + 5f;
            }
        }

        private void Survey()
        {
            TrainController tc = TrainController.Shared;
            Graph graph = Graph.Shared;
            BaseLocomotive loco = tc != null && graph != null ? tc.SelectedLocomotive : null;
            if (loco == null || loco.IsInBardo || loco.set == null)
            {
                Active = false;
                return;
            }
            if (loco.id != _locoId)
            {
                _locoId = loco.id;
                _direction = Car.End.F;
            }
            LocoName = loco.Ident.ToString();

            // Direction of travel, as seen from the engine. Keep the last one while stopped.
            if (loco.velocity > 0.05f)
                _direction = Car.End.F;
            else if (loco.velocity < -0.05f)
                _direction = Car.End.R;
            Reversing = _direction == Car.End.R;
            SpeedMph = Mathf.Abs(loco.velocity) * 2.23694f;

            // Head end: walk the cut from the engine in that direction to the last car.
            Car car = loco;
            Car.End end = _direction;
            float length = loco.carLength;
            for (int guard = 0; guard < 500; guard++)
            {
                Car next = car.CoupledTo(car.EndToLogical(end));
                if (next == null)
                    break;
                end = next.CoupledTo(next.EndToLogical(Car.End.F)) == car ? Car.End.R : Car.End.F;
                car = next;
                length += car.carLength;
            }
            // The rest of the cut behind the engine.
            Car back = loco;
            Car.End backEnd = _direction == Car.End.F ? Car.End.R : Car.End.F;
            for (int guard = 0; guard < 500; guard++)
            {
                Car next = back.CoupledTo(back.EndToLogical(backEnd));
                if (next == null)
                    break;
                backEnd = next.CoupledTo(next.EndToLogical(Car.End.F)) == back ? Car.End.R : Car.End.F;
                back = next;
                length += back.carLength;
            }
            TrainLength = length;

            Location head = end == Car.End.F ? car.LocationF : car.LocationR.Flipped();
            IGraphView view = graph.Current;
            float ahead = Mathf.Clamp(Settings.Current.AheadMiles, 0.5f, 6f) * 1609.34f;
            float behind = TrainLength + 60f;

            // Walk back first (to behind the rear car), then forward.
            _pos.Clear();
            _dist.Clear();
            _limit.Clear();
            var behindPts = new List<(float d, Vector3 p, int lim)>();
            Location loc = head;
            for (float d = 0f; d < behind; d += Spacing)
            {
                try
                {
                    loc = view.LocationByMoving(loc, -Spacing, false, Graph.EndOfTrackHandling.Throw);
                }
                catch (Exception)
                {
                    break;
                }
                behindPts.Add((-(d + Spacing), graph.GetPosition(loc), Limit(loc)));
            }
            for (int i = behindPts.Count - 1; i >= 0; i--)
            {
                _dist.Add(behindPts[i].d);
                _pos.Add(behindPts[i].p);
                _limit.Add(behindPts[i].lim);
            }
            _dist.Add(0f);
            _pos.Add(graph.GetPosition(head));
            _limit.Add(Limit(head));

            bool endOfTrack = false;
            loc = head;
            float startAt = Spacing;
            if (FollowRoute(loco, graph, head, ahead))
                startAt = ahead + 1f; // the route walk filled in the way ahead
            for (float d = startAt; d <= ahead; d += Spacing)
            {
                try
                {
                    loc = view.LocationByMoving(loc, Spacing, false, Graph.EndOfTrackHandling.Throw);
                }
                catch (Exception)
                {
                    endOfTrack = true;
                    break;
                }
                _dist.Add(d);
                _pos.Add(graph.GetPosition(loc));
                _limit.Add(Limit(loc));
            }

            Samples.Clear();
            int n = _pos.Count;
            for (int i = 0; i < n; i++)
            {
                // Grade over ~100 m centred here, so short bumps in the data don't jump around.
                int a = Mathf.Max(0, i - 2), b = Mathf.Min(n - 1, i + 2);
                float run = HorizontalDistance(a, b);
                float grade = run > 1f ? (_pos[b].y - _pos[a].y) / run * 100f : 0f;

                // Degree of curve from the heading change across neighbouring samples.
                float curve = 0f;
                if (i > 0 && i < n - 1)
                {
                    Vector3 h1 = _pos[i] - _pos[i - 1], h2 = _pos[i + 1] - _pos[i];
                    h1.y = 0f;
                    h2.y = 0f;
                    float len = (h1.magnitude + h2.magnitude) * 0.5f;
                    if (len > 1f)
                        curve = Vector3.Angle(h1, h2) * (30.48f / len);
                }
                Samples.Add(new Sample
                {
                    D = _dist[i],
                    Elev = _pos[i].y,
                    Grade = grade,
                    Curve = curve,
                    LimitMph = _limit[i],
                    EndOfTrack = endOfTrack && i == n - 1,
                });
            }
            Active = Samples.Count > 2;
        }

        private static readonly FieldInfo RouteField = typeof(AutoEngineerPlanner).GetField("_route", BindingFlags.Instance | BindingFlags.NonPublic);
        private static readonly FieldInfo StartField = typeof(AutoEngineerPlanner).GetField("_startStepIndex", BindingFlags.Instance | BindingFlags.NonPublic);
        private static readonly FieldInfo OrdersField = typeof(AutoEngineerPlanner).GetField("_orders", BindingFlags.Instance | BindingFlags.NonPublic);

        // The track pieces of the Auto Engineer's route from here on, as far as it runs the same way.
        private static List<TrackSegment> RouteAhead(BaseLocomotive loco)
        {
            AutoEngineerPlanner planner = loco.AutoEngineerPlanner;
            if (planner == null || RouteField == null || StartField == null)
                return null;
            object orders = OrdersField?.GetValue(planner);
            object waypoint = orders?.GetType().GetProperty("Waypoint")?.GetValue(orders);
            if (waypoint == null)
                return null;
            if (!(RouteField.GetValue(planner) is List<RouteSearch.Step> route) || route.Count < 2)
                return null;
            int start = Mathf.Clamp((int)StartField.GetValue(planner), 0, route.Count - 1);
            var segments = new List<TrackSegment>();
            ConsistEnd lead = route[start].LeadingEnd;
            for (int i = start; i < route.Count; i++)
            {
                if (i > start + 1 && route[i].LeadingEnd != lead)
                    break; // the route reverses here; the chart stops at the turn
                TrackSegment seg = route[i].Location.segment;
                if (seg != null && (segments.Count == 0 || segments[segments.Count - 1] != seg))
                    segments.Add(seg);
            }
            return segments.Count >= 1 ? segments : null;
        }

        // Fills in the way ahead along the Auto Engineer's route. False (and nothing added) if there's
        // no route, or it doesn't lead on from the head end the way the train is going.
        private bool FollowRoute(BaseLocomotive loco, Graph graph, Location head, float ahead)
        {
            List<TrackSegment> path;
            try
            {
                path = RouteAhead(loco);
            }
            catch (Exception)
            {
                return false;
            }
            if (path == null)
                return false;
            int at = path.IndexOf(head.segment);
            if (at < 0)
                return false;
            path = path.GetRange(at, path.Count - at);

            // Which end of the head's piece the route leaves by: the node it shares with the next piece,
            // or (on the last piece) the waypoint's end, taken as the way the train faces.
            TrackSegment first = path[0];
            TrackNode exit;
            if (path.Count > 1)
                exit = Shared(first, path[1]);
            else
                exit = null;
            Vector3 headPos = graph.GetPosition(head);
            if (exit == null)
                return false;
            // The route must lead on the way the train is going, not back behind it.
            Vector3 stepPos;
            try
            {
                stepPos = graph.GetPosition(graph.Current.LocationByMoving(head, 2f, false, Graph.EndOfTrackHandling.Throw));
            }
            catch (Exception)
            {
                return false;
            }
            if (Flat(stepPos, exit.Position) > Flat(headPos, exit.Position))
                return false;

            TrackNode entry = first.GetOtherNode(exit);
            float offset = DistanceFrom(head, entry);   // the head's distance along its piece from entry
            float d = 0f;
            float along = offset + Spacing;               // next sample, measured along the current piece
            for (int i = 0; i < path.Count && d < ahead; i++)
            {
                TrackSegment seg = path[i];
                if (i > 0)
                {
                    entry = Shared(path[i - 1], seg);
                    if (entry == null)
                        break;
                }
                float length = seg.GetLength();
                int limit = Limit(new Location(seg, 0f, seg.EndForNode(entry)));
                while (along <= length && d < ahead)
                {
                    d += Spacing;
                    _dist.Add(d);
                    _pos.Add(graph.GetPosition(new Location(seg, along, seg.EndForNode(entry))));
                    _limit.Add(limit);
                    along += Spacing;
                }
                along -= length;
            }
            return _dist.Count > 0 && _dist[_dist.Count - 1] > 0f;
        }

        private static TrackNode Shared(TrackSegment a, TrackSegment b)
        {
            if (a.a == b.a || a.a == b.b)
                return a.a;
            if (a.b == b.a || a.b == b.b)
                return a.b;
            return null;
        }

        // How far a location is along its piece from the given end node.
        private static float DistanceFrom(Location loc, TrackNode node)
        {
            TrackSegment seg = loc.segment;
            return loc.end == seg.EndForNode(node) ? loc.distance : seg.GetLength() - loc.distance;
        }

        private static float Flat(Vector3 a, Vector3 b)
        {
            a.y = 0f;
            b.y = 0f;
            return Vector3.Distance(a, b);
        }

        private float HorizontalDistance(int a, int b)
        {
            float sum = 0f;
            for (int i = a; i < b; i++)
            {
                Vector3 d = _pos[i + 1] - _pos[i];
                d.y = 0f;
                sum += d.magnitude;
            }
            return sum;
        }

        private static int Limit(Location loc)
        {
            try
            {
                return loc.segment != null ? loc.segment.EffectiveSpeedLimitMph : 0;
            }
            catch (Exception)
            {
                return 0;
            }
        }
    }
}
