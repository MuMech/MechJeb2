#nullable enable

using System;
using System.Collections.Generic;
using System.Linq;
using MechJebLib.Planes.Paths;
using MechJebLib.Planes.Procedures;
using MechJebLib.Primitives;
using UnityEngine;
using Upgradeables;
using static MechJebLib.Utils.Statics;

namespace MuMech
{
    /// <summary>
    ///     A runway of the game, to be used from both ends.  Those of stock are given in metres from the transform of their
    ///     buildings: they keep their size on a rescaled planet, so their latitudes and longitudes don't stay.  Others come from
    ///     the Runways nodes of the MechJeb2Landing configs.
    /// </summary>
    public sealed class RunwaySite
    {
        /// <summary>The two ends of a runway in the axes of a transform: right, up, forward [m].</summary>
        private readonly struct Ends
        {
            public readonly Vector3 First, Second;
            public readonly double  Width;

            public Ends(Vector3 first, Vector3 second, double width)
            {
                First  = first;
                Second = second;
                Width  = width;
            }
        }

        private readonly struct End
        {
            public readonly double Latitude, Longitude, Height;

            public End(double latitude, double longitude, double height)
            {
                Latitude  = latitude;
                Longitude = longitude;
                Height    = height;
            }

            public V3 Place => Globe.Place(Deg2Rad(Latitude), Deg2Rad(Longitude));
        }

        // measured on their colliders (level 1 is the dirt strip)
        private static readonly Ends[] _kscByLevel =
        {
            new Ends(new Vector3(-7.5f, 0.2f, -1140), new Vector3(-7.5f, 0.4f, 1195), 40),
            new Ends(new Vector3(-6.1f, 0.3f, -1203), new Vector3(-6.1f, 0.3f, 1322), 70),
            new Ends(new Vector3(-6.1f, 0, -1198), new Vector3(-6.1f, 0, 1322), 70)
        };

        private static readonly Dictionary<string, Ends> _launchSites = new Dictionary<string, Ends>
        {
            { "Island_Airfield", new Ends(new Vector3(594.5f, 17.7f, -378.4f), new Vector3(-716, 17.85f, -123.4f), 45) },
            { "Desert_Airfield", new Ends(new Vector3(-4.9f, -2.5f, 850), new Vector3(-4.9f, -2.5f, -774), 60) }
        };

        private const string KSC              = "KSC Runway";
        private const double WIDTH_OF_ADDED   = 40;
        private const double SHORTEST_RUNWAY  = 100;

        public readonly string        Name;
        public readonly CelestialBody Body;

        private readonly End    _start, _end;
        private readonly double _width;

        private RunwaySite(string name, CelestialBody body, End start, End end, double width)
        {
            Name   = name;
            Body   = body;
            _start = start;
            _end   = end;
            _width = width;
        }

        /// <summary>For flights towards the second end, or back.</summary>
        internal Runway InDirection(bool reversed)
        {
            var runway = new Runway(Name, _start.Place, _end.Place, _start.Height, _end.Height, _width, Body.Radius);
            return reversed ? runway.Reversed(Body.Radius) : runway;
        }

        /// <summary>The runways on a body where they are now.  For stock's, a vessel has to be around that body.</summary>
        public static List<RunwaySite> On(CelestialBody body)
        {
            var sites = new List<RunwaySite>();
            AddKsc(sites, body);
            AddLaunchSites(sites, body);
            AddFromConfigs(sites, body);
            return sites;
        }

        private static void AddKsc(List<RunwaySite> sites, CelestialBody body)
        {
            PSystemSetup.SpaceCenterFacility facility = PSystemSetup.Instance.GetSpaceCenterFacility("Runway");
            if (facility == null || facility.facilityTransform == null || facility.hostBody != body)
                return;

            UpgradeableObject building = facility.facilityTransform.GetComponentInChildren<UpgradeableObject>(true);
            int highest = _kscByLevel.Length - 1;
            int level = building != null ? Math.Min(building.FacilityLevel, highest) : highest;
            sites.Add(Measured(KSC, body, facility.facilityTransform, _kscByLevel[level]));
        }

        private static void AddLaunchSites(List<RunwaySite> sites, CelestialBody body)
        {
            foreach (LaunchSite site in PSystemSetup.Instance.LaunchSites)
                if (site.Body == body && site.launchSiteTransform != null && _launchSites.TryGetValue(site.name, out Ends ends))
                    sites.Add(Measured(KSP.Localization.Localizer.Format(site.launchSiteName), body, site.launchSiteTransform, ends));
        }

        private static RunwaySite Measured(string name, CelestialBody body, Transform anchor, in Ends ends) =>
            new RunwaySite(name, body, EndAt(body, anchor, ends.First), EndAt(body, anchor, ends.Second), ends.Width);

        /// <summary>In metres: the scale of the transform isn't used.</summary>
        private static End EndAt(CelestialBody body, Transform anchor, Vector3 place)
        {
            Vector3 position = anchor.position + place.x * anchor.right + place.y * anchor.up + place.z * anchor.forward;
            body.GetLatLonAlt(position, out double latitude, out double longitude, out double height);
            return new End(latitude, longitude, height);
        }

        // ---- added by configs ----

        private static void AddFromConfigs(List<RunwaySite> sites, CelestialBody body)
        {
            foreach (UrlDir.UrlConfig config in GameDatabase.Instance.GetConfigs("MechJeb2Landing"))
            {
                ConfigNode list = config.config.GetNode("Runways");
                if (list == null)
                    continue;

                foreach (ConfigNode node in list.GetNodes("Runway"))
                {
                    RunwaySite? site = FromNode(node, body);
                    if (site != null && !IsKnown(sites, site))
                        sites.Add(site);
                }
            }
        }

        private static RunwaySite? FromNode(ConfigNode node, CelestialBody body)
        {
            string name = node.GetValue("name") ?? "";
            string bodyName = node.GetValue("body") ?? Planetarium.fetch.Home.bodyName;
            if (bodyName != body.bodyName || IsStock(name))
                return null;
            if (!TryReadEnd(node.GetNode("start"), out End start) || !TryReadEnd(node.GetNode("end"), out End end))
                return null;

            bool hasLength = body.Radius * Globe.Angle(start.Place, end.Place) > SHORTEST_RUNWAY;
            double width = WIDTH_OF_ADDED;
            node.TryGetValue("width", ref width);
            return hasLength ? new RunwaySite(name, body, start, end, width) : null;
        }

        /// <summary>LandingSites.cfg has these too, at places that are only right on a planet of stock's size.</summary>
        private static bool IsStock(string name) =>
            name.StartsWith("KSC Runway") || name.StartsWith("Island Runway") || name.StartsWith("Desert Runway");

        private static bool TryReadEnd(ConfigNode? node, out End end)
        {
            double latitude = 0;
            double longitude = 0;
            double height = 0;
            bool isComplete = node != null && node.TryGetValue("latitude", ref latitude) && node.TryGetValue("longitude", ref longitude)
                && node.TryGetValue("altitude", ref height);
            end = new End(latitude, longitude, height);
            return isComplete;
        }

        /// <summary>The configs list a runway once for each direction.</summary>
        private static bool IsKnown(List<RunwaySite> sites, RunwaySite added)
        {
            const double NEAR = 200;
            return sites.Any(site => DistanceBetween(site._start, added._end) < NEAR || DistanceBetween(site._start, added._start) < NEAR);

            double DistanceBetween(in End a, in End b) => added.Body.Radius * Globe.Angle(a.Place, b.Place);
        }
    }
}
