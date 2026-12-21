using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using UnityEngine;
using static MechJebLib.Utils.Statics;

namespace MuMech
{
    /// <summary>
    ///     The landing sites: LandingSites.cfg and the user's MechJeb2Landing configs, KSP's launch sites, Kerbal Konstructs' and
    ///     KSCSwitcher's, read once per game in flight. The KSC sites follow where the game has its buildings.
    /// </summary>
    public static class MechJebLandingSites
    {
        public const string KSC_PAD_SITE = "KSC Pad";

        public struct LandingSite
        {
            public string        Name;
            public CelestialBody Body;
            public double        Latitude;
            public double        Longitude;
        }

        // the sites of LandingSites.cfg that are KSC buildings: the game's facility, and the spawn point a vessel stands on
        private static readonly (string Site, string Facility, string SpawnPoint)[] _kscSites =
        {
            (KSC_PAD_SITE, "LaunchPad", "LaunchPad"),
            ("VAB", "VAB", null)
        };

        /// <summary>Null until read, in the first flight scene.</summary>
        public static List<LandingSite> Sites { get; private set; }

        // the KSP launch sites already in Sites
        private static readonly HashSet<LaunchSite> _launchSitesAdded = new HashSet<LaunchSite>();

        /// <summary>Reads the list in a flight scene if it isn't yet, and updates the KSC sites. False outside a flight scene before the list was read.</summary>
        public static bool EnsureLoaded()
        {
            if (Sites == null)
            {
                if (!HighLogic.LoadedSceneIsFlight) return false;
                Init();
            }

            if (HighLogic.LoadedSceneIsFlight)
                UseRealKscSites();
            return true;
        }

        /// <summary>The site of that name on that body.</summary>
        public static bool TryFind(string name, CelestialBody body, out LandingSite site)
        {
            int index = Sites?.FindIndex(x => x.Name == name && x.Body == body) ?? -1;
            site = index >= 0 ? Sites[index] : default;
            return index >= 0;
        }

        // LandingSites.cfg holds stock positions. The KSC keeps its size on a rescaled planet, so the latitude and longitude
        // of its buildings change with the scale, and KSCSwitcher moves them altogether. The game knows where they are.
        // A site is only updated from a vessel around its body, so call this again where a site is used.
        public static void UseRealKscSites()
        {
            if (Sites == null)
                return;

            AddLaunchSites();

            foreach ((string site, string facilityName, string spawnPointName) in _kscSites)
            {
                PSystemSetup.SpaceCenterFacility facility = PSystemSetup.Instance.GetSpaceCenterFacility(facilityName);
                if (facility?.hostBody == null)
                    continue;

                // a user config can have a site of the same name on another body
                int index = Sites.FindIndex(x => x.Name == site && x.Body == facility.hostBody);

                if (index < 0 || !TryGetPosition(facility, spawnPointName, out double latitude, out double longitude))
                    continue;

                Sites[index] = new LandingSite { Name = site, Latitude = latitude, Longitude = longitude, Body = facility.hostBody };
            }
        }

        // cos(latitude), kept from 0 so a step near a pole stays finite
        public static double ParallelScale(double latitude) => Math.Max(Math.Cos(latitude * UtilMath.Deg2Rad), 0.01);

        // KSP sets a launch site's spawn point when the site's city is placed, once its body's terrain has started: a session that
        // loads straight into a flight around another body has them unset. A site is listed once its position is known: set by
        // KSP, or written by a mod that places its sites itself, which leaves latlonaltSet false.
        private static void AddLaunchSites()
        {
            foreach (LaunchSite site in PSystemSetup.Instance.LaunchSites)
            {
                if (site.spawnPoints.Length == 0 || _launchSitesAdded.Contains(site)) continue;
                LaunchSite.SpawnPoint point = site.spawnPoints[0];
                if (!point.latlonaltSet && point.latitude == 0 && point.longitude == 0) continue;
                Sites.Add(new LandingSite { Name = point.name.Replace("_", " "), Latitude = point.latitude, Longitude = point.longitude, Body = site.Body });
                _launchSitesAdded.Add(site);
            }
        }

        private static bool TryGetPosition(PSystemSetup.SpaceCenterFacility facility, string spawnPointName, out double latitude,
            out double longitude)
        {
            PSystemSetup.SpaceCenterFacility.SpawnPoint spawnPoint = spawnPointName != null ? facility.GetSpawnPoint(spawnPointName) : null;

            if (spawnPoint != null && spawnPoint.latlonaltSet)
            {
                latitude  = spawnPoint.latitude;
                longitude = spawnPoint.longitude;
                return true;
            }

            // The game sets the spawn point when a scene goes through the KSC. Loading straight into a flight doesn't, and
            // doesn't build the pad's model either, so take the facility, a few metres from the pad's spawn point. Its
            // float position is only precise near the origin, so only for a vessel around the same body.
            if (facility.facilityTransform == null || facility.hostBody != FlightGlobals.currentMainBody)
            {
                latitude = longitude = 0;
                return false;
            }

            facility.hostBody.GetLatLonAlt(facility.facilityTransform.position, out latitude, out longitude, out _);
            return true;
        }

        private static void Print(object message) => MonoBehaviour.print("[MechJeb2] " + message);

        private static void Init()
        {
            Sites = new List<LandingSite>();

            // Import landing sites from users createded .cfg
            foreach (UrlDir.UrlConfig mjConf in GameDatabase.Instance.GetConfigs("MechJeb2Landing"))
            {
                ConfigNode sites = mjConf.config.GetNode("LandingSites");
                if (sites == null)
                {
                    Print("Ignore a MechJeb2Landing config without a LandingSites node: " + mjConf.url);
                    continue;
                }

                foreach (ConfigNode site in sites.GetNodes("Site"))
                {
                    Print("site " + site);
                    string launchSiteName = site.GetValue("name");
                    string lat = site.GetValue("latitude");
                    string lon = site.GetValue("longitude");

                    if (launchSiteName == null || lat == null || lon == null)
                    {
                        Print("Ignore landing site with null value");
                        continue;
                    }

                    if (!double.TryParse(lat, NumberStyles.Float, CultureInfo.InvariantCulture, out double latitude)) continue;
                    if (!double.TryParse(lon, NumberStyles.Float, CultureInfo.InvariantCulture, out double longitude)) continue;

                    string bodyName = site.GetValue("body");
                    CelestialBody body = bodyName != null ? FlightGlobals.Bodies.Find(b => b.bodyName == bodyName) : Planetarium.fetch.Home;

                    // the same name can be a site on two bodies
                    if (Sites.All(p => p.Name != launchSiteName || p.Body != body))
                    {
                        Print("Adding " + launchSiteName);
                        Sites.Add(new LandingSite { Name = launchSiteName, Latitude = latitude, Longitude = longitude, Body = body });
                    }
                }
            }

            // Import KSP launch sites
            _launchSitesAdded.Clear();
            AddLaunchSites();

            // Import KerbTown/Kerbal-Konstructs launch site
            foreach (UrlDir.UrlConfig config in GameDatabase.Instance.GetConfigs("STATIC"))
            {
                foreach (ConfigNode instances in config.config.GetNodes("Instances"))
                {
                    string bodyName = instances.GetValue("CelestialBody");
                    string radialPos = instances.GetValue("RadialPosition");
                    string launchSiteName = instances.GetValue("LaunchSiteName");
                    string launchSiteType = instances.GetValue("LaunchSiteType");

                    if (bodyName == null || radialPos == null || launchSiteName == null || launchSiteType == null ||
                        launchSiteType != "VAB")
                    {
                        continue;
                    }

                    Vector3d pos = ConfigNode.ParseVector3D(radialPos).normalized;
                    CelestialBody body = FlightGlobals.Bodies.Find(b => b.bodyName == bodyName);

                    double latitude = SafeAsin(pos.y) * UtilMath.Rad2Deg;
                    double longitude = Math.Atan2(pos.z, pos.x) * UtilMath.Rad2Deg;

                    if (body != null && Sites.All(p => p.Name != launchSiteName || p.Body != body))
                    {
                        Sites.Add(new LandingSite { Name = launchSiteName, Latitude = !double.IsNaN(latitude) ? latitude : 0, Longitude = !double.IsNaN(longitude) ? longitude : 0, Body = body });
                    }
                }
            }

            // Import RSS Launch sites
            UrlDir.UrlConfig rssSites = GameDatabase.Instance.GetConfigs("KSCSWITCHER").FirstOrDefault();
            if (rssSites != null)
            {
                ConfigNode launchSites = rssSites.config.GetNode("LaunchSites");
                if (launchSites != null)
                {
                    foreach (ConfigNode site in launchSites.GetNodes("Site"))
                    {
                        string launchSiteName = site.GetValue("displayName");
                        ConfigNode pqsCity = site.GetNode("PQSCity");
                        if (pqsCity == null)
                        {
                            continue;
                        }

                        string lat = pqsCity.GetValue("latitude");
                        string lon = pqsCity.GetValue("longitude");

                        if (launchSiteName == null || lat == null || lon == null)
                        {
                            continue;
                        }

                        if (!double.TryParse(lat, NumberStyles.Float, CultureInfo.InvariantCulture, out double latitude)) continue;
                        if (!double.TryParse(lon, NumberStyles.Float, CultureInfo.InvariantCulture, out double longitude)) continue;

                        if (Sites.All(p => p.Name != launchSiteName || p.Body != Planetarium.fetch.Home))
                        {
                            Sites.Add(new LandingSite { Name = launchSiteName, Latitude = latitude, Longitude = longitude, Body = Planetarium.fetch.Home });
                        }
                    }
                }
            }
        }
    }
}
