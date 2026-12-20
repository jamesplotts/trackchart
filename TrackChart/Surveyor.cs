using System;
using System.Collections.Generic;
using System.Reflection;
using Game.Messages;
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

            // Direction of travel, as seen from the engine. Keep the last one while stopped,
            // except when an Auto Engineer waypoint is active (follow the ordered direction).
            bool hasWaypoint = TryGetWaypointOrders(loco, out Orders orders);
            if (loco.velocity > 0.05f)
                _direction = Car.End.F;
            else if (loco.velocity < -0.05f)
                _direction = Car.End.R;
            else if (hasWaypoint)
                _direction = orders.Forward ? Car.End.F : Car.End.R;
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
            if (hasWaypoint && FollowRoute(loco, graph, view, head, ahead, out endOfTrack))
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

        private static bool TryGetWaypointOrders(BaseLocomotive loco, out Orders orders)
        {
            orders = default;
            AutoEngineerPlanner planner = loco.AutoEngineerPlanner;
            if (planner == null || OrdersField == null)
                return false;
            if (!(OrdersField.GetValue(planner) is Orders o))
                return false;
            orders = o;
            return o.Mode == AutoEngineerMode.Waypoint && o.Waypoint.HasValue;
        }

        // Fills in the way ahead along the Auto Engineer's planned route, up to the waypoint or
        // where the route reverses. False (and nothing added) if there's no route, or it doesn't
        // lead on from the head end the way the train is going.
        private bool FollowRoute(BaseLocomotive loco, Graph graph, IGraphView view, Location head, float ahead, out bool endOfTrack)
        {
            endOfTrack = false;
            AutoEngineerPlanner planner = loco.AutoEngineerPlanner;
            if (planner == null || RouteField == null || StartField == null || head.segment == null)
                return false;
            if (!(RouteField.GetValue(planner) is List<RouteSearch.Step> route) || route.Count < 2)
                return false;

            int start = Mathf.Clamp((int)StartField.GetValue(planner), 0, route.Count - 1);
            if (start >= route.Count - 1)
                return false;

            // Find the end of the current continuous leg (stop where the route reverses).
            StepDirection legDir = route[start + 1].Direction;
            ConsistEnd legLead = route[start + 1].LeadingEnd;
            int legEnd = start + 1;
            bool reversed = false;
            for (int i = start + 2; i < route.Count; i++)
            {
                if (route[i].Direction != legDir || route[i].LeadingEnd != legLead)
                {
                    reversed = true;
                    break;
                }
                legEnd = i;
            }

            // Locate the train's head on this leg, matching both segment and direction of travel.
            int at = -1;
            for (int i = start + 1; i <= legEnd; i++)
            {
                Location stepLoc = route[i].Location;
                if (stepLoc.segment == head.segment && stepLoc.end == head.end)
                {
                    at = i;
                    break;
                }
            }
            if (at < 0 && start > 0)
            {
                RouteSearch.Step prev = route[start];
                if (prev.Node != null && prev.Direction == legDir && prev.LeadingEnd == legLead
                    && prev.Location.segment == head.segment && prev.Location.end == head.end)
                {
                    at = start;
                }
            }

            // If the head coupler sits on the segment immediately entering route[start + 1], walk it first.
            bool prependHead = false;
            if (at < 0)
            {
                Location firstLoc = route[start + 1].Location;
                TrackNode headExit = head.segment.NodeForEnd(head.end.Flipped());
                TrackNode firstEntry = firstLoc.segment != null ? firstLoc.segment.NodeForEnd(firstLoc.end) : null;
                if (headExit != null && headExit == firstEntry)
                {
                    prependHead = true;
                    at = start + 1;
                }
                else
                {
                    return false;
                }
            }

            int beforeCount = _dist.Count;
            float d = 0f;
            float along = head.distance + Spacing;
            if (prependHead)
            {
                float headLen = head.segment.GetLength();
                int headLimit = Limit(head);
                while (along <= headLen && d + Spacing <= ahead + 0.01f)
                {
                    d += Spacing;
                    _dist.Add(d);
                    _pos.Add(graph.GetPosition(new Location(head.segment, along, head.end)));
                    _limit.Add(headLimit);
                    along += Spacing;
                }
                along -= headLen;
            }

            TrackSegment prevSeg = prependHead ? head.segment : null;
            TrackSegment.End prevEnd = head.end;
            TrackNode prevExit = prependHead ? head.segment.NodeForEnd(head.end.Flipped()) : null;
            float prevSegEnd = 0f;
            bool reachedLegEnd = false;

            for (int i = at; i <= legEnd && d < ahead; i++)
            {
                RouteSearch.Step step = route[i];
                Location stepLoc = step.Location;
                TrackSegment seg = stepLoc.segment;
                if (seg == null)
                    break;

                if (i > at)
                {
                    if (seg == prevSeg && stepLoc.end == prevEnd)
                    {
                        along += prevSegEnd;
                    }
                    else
                    {
                        TrackNode curEntry = seg.NodeForEnd(stepLoc.end);
                        if (prevExit != null && curEntry != prevExit)
                        {
                            // A reversal stop point can span intermediate segments via LocationByMoving.
                            if (step.Node == null && step.Distance > 0f && prevSeg != null)
                            {
                                Location moveLoc = new Location(prevSeg, prevSegEnd, prevEnd);
                                float walked = 0f;
                                float stepMove = along > 0.01f ? along : Spacing;
                                while (walked + stepMove <= step.Distance && d + Spacing <= ahead + 0.01f)
                                {
                                    try
                                    {
                                        moveLoc = view.LocationByMoving(moveLoc, stepMove, false, Graph.EndOfTrackHandling.Throw);
                                    }
                                    catch (Exception)
                                    {
                                        break;
                                    }
                                    walked += stepMove;
                                    d += Spacing;
                                    _dist.Add(d);
                                    _pos.Add(graph.GetPosition(moveLoc));
                                    _limit.Add(Limit(moveLoc));
                                    stepMove = Spacing;
                                }
                                float rem = step.Distance - walked;
                                if (rem >= 2f && d + rem <= ahead + 0.01f)
                                {
                                    try
                                    {
                                        moveLoc = view.LocationByMoving(moveLoc, rem, false, Graph.EndOfTrackHandling.Throw);
                                        d += rem;
                                        _dist.Add(d);
                                        _pos.Add(graph.GetPosition(moveLoc));
                                        _limit.Add(Limit(moveLoc));
                                    }
                                    catch (Exception) { }
                                }
                                reachedLegEnd = i == legEnd;
                            }
                            break;
                        }
                    }
                }

                float segLen = seg.GetLength();
                float segEnd = Mathf.Clamp(stepLoc.distance, 0f, segLen);
                int limit = Limit(stepLoc);
                while (along <= segEnd && d + Spacing <= ahead + 0.01f)
                {
                    d += Spacing;
                    _dist.Add(d);
                    _pos.Add(graph.GetPosition(new Location(seg, along, stepLoc.end)));
                    _limit.Add(limit);
                    along += Spacing;
                }

                if (i == legEnd)
                {
                    reachedLegEnd = true;
                    if (step.Node == null || reversed)
                    {
                        float rem = segEnd - (along - Spacing);
                        if (rem >= 2f && d + rem <= ahead + 0.01f)
                        {
                            d += rem;
                            _dist.Add(d);
                            _pos.Add(graph.GetPosition(new Location(seg, segEnd, stepLoc.end)));
                            _limit.Add(limit);
                        }
                    }
                    else if (d < ahead)
                    {
                        // Route was cut short by a CTC search limit; continue along switches as set.
                        Location tail = new Location(seg, segLen, stepLoc.end);
                        float stepMove = along - segEnd;
                        if (stepMove < 0.01f)
                            stepMove = Spacing;
                        while (d + Spacing <= ahead + 0.01f)
                        {
                            try
                            {
                                tail = view.LocationByMoving(tail, stepMove, false, Graph.EndOfTrackHandling.Throw);
                            }
                            catch (Exception)
                            {
                                endOfTrack = true;
                                break;
                            }
                            d += Spacing;
                            _dist.Add(d);
                            _pos.Add(graph.GetPosition(tail));
                            _limit.Add(Limit(tail));
                            stepMove = Spacing;
                        }
                    }
                    break;
                }

                along -= segEnd;
                prevSeg = seg;
                prevEnd = stepLoc.end;
                prevExit = step.Node ?? seg.NodeForEnd(stepLoc.end.Flipped());
                prevSegEnd = segEnd;
            }

            if (_dist.Count > beforeCount || reachedLegEnd)
                return true;
            return false;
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
