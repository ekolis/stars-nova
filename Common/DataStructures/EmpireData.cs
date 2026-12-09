#region Copyright Notice
// ============================================================================
// Copyright (C) 2008 Ken Reed
// Copyright (C) 2009-2012 The Stars-Nova Project
//
// This file is part of Stars-Nova.
// See <http://sourceforge.net/projects/stars-nova/>.
//
// This program is free software; you can redistribute it and/or modify
// it under the terms of the GNU General Public License version 2 as
// published by the Free Software Foundation.
//
// This program is distributed in the hope that it will be useful,
// but WITHOUT ANY WARRANTY; without even the implied warranty of
// MERCHANTABILITY or FITNESS FOR A PARTICULAR PURPOSE.  See the
// GNU General Public License for more details.
//
// You should have received a copy of the GNU General Public License
// along with this program.  If not, see <http://www.gnu.org/licenses/>
// ============================================================================
#endregion

namespace Nova.Common
{
    using System;
    using System.Collections.Generic;
    using System.Linq;
    using System.Xml;
    
    using Nova.Common.Components;
    using Nova.Common.DataStructures;
    using Nova.Common.Waypoints;

    public enum PlayerRelation
    {
        Enemy,
        Neutral,
        Friend
    }
 
    /// <summary>
    /// Race specific data that may change from year-to-year that must be passed to
    /// the Nova console/server. 
    /// </summary>
    [Serializable]
    public class EmpireData
    {
        private ushort      empireId;
        
        /// <summary>
        /// The year that corresponds to this data. Normally the current game year.
        /// </summary>
        public int          TurnYear                = Global.StartingYear;  

        /// <summary>
        /// Set to true when submit turn is selected in the client. Indicates when orders are ready for processing by the server.
        /// </summary>
        public bool         TurnSubmitted           = false;

        /// <summary>
        /// The last game year for which a turn was submitted. Should be the previous game year until the current year is submitted. May be several years previous if turns were skipped. 
        /// </summary>
        public int          LastTurnSubmitted       = 0;             

        private Race        race                    = new Race(); // This empire's race.
        
        public int          ResearchBudget          = 10; // % of resources allocated to research

        /// <summary>
        /// Current levels of technology.
        /// </summary>
        public TechLevel    ResearchLevels          = new TechLevel(); 
        public TechLevel    ResearchResources       = new TechLevel(); // current cumulative resources on technologies
        public TechLevel    ResearchTopics          = new TechLevel(); // order of researching
        
        public RaceComponents   AvailableComponents;
        public Dictionary<long, ShipDesign> Designs     = new Dictionary<long, ShipDesign>(); 
        
        public StarList OwnedStars = new StarList();
        public Dictionary<string, StarIntel> StarReports  = new Dictionary<string, StarIntel>();
        
        public FleetList OwnedFleets = new FleetList();
        public Dictionary<long, FleetIntel> FleetReports  = new Dictionary<long, FleetIntel>();
        
        // This is Fleet Limbo~
        // ??? What is this for?
        public List<Fleet> TemporaryFleets = new List<Fleet>();
        
        public Dictionary<ushort, EmpireIntel>  EmpireReports   = new Dictionary<ushort, EmpireIntel>();
        
        public Dictionary<string, BattlePlan>   BattlePlans     = new Dictionary<string, BattlePlan>();
        
        public List<BattleReport> BattleReports = new List<BattleReport>();
        
        // See associated properties.
        private long        fleetCounter             = 0;
        private long        designCounter            = 0;
        
        public Race Race
        {
            get
            {
                return this.race;
            }
            
            set
            {
                if (value != null)
                {
                    race = value;
                }
            }
        }
        
        /// <summary>
        /// Sets or gets this empires unique integer Id.
        /// </summary>
        public ushort Id
        {
            get
            {
                return empireId;
            }
            
            set
            {
                // Empire Id should only be set on game creation, from a simple 0-127 int.
                if (value > 127)    
                { 
                    throw new ArgumentException("EmpireId out of range"); 
                }  
                empireId = value;
            }
        }
        
        /// <summary>
        /// Gets the next available Fleet Key from the internal FleetCounter.
        /// </summary>
        public long GetNextFleetKey()
        {
            ++fleetCounter;
            return (long)fleetCounter | ((long)empireId << 32);
        }

        /// <summary>
        /// Gets the next available Key for the empire.
        /// </summary>
        public long GetNextDesignKey()
        {
            ++designCounter;
            return (long)designCounter | ((long)empireId << 32);
        }

        /// <summary>
        /// Default constructor.
        /// </summary>
        public EmpireData() 
        {
            Initialize();
            BattlePlans.Add("Default", new BattlePlan());
        }

        protected virtual void Initialize()
        {
            AvailableComponents = new RaceComponents();
        }

        /// <summary>
        /// Determine if this empire wishes to treat lamb as an enemy.
        /// </summary>
        /// <param name="lamb">The id of the empire who may be attacked.</param>
        /// <returns>true if lamb is one of this empire's enemies, otherwise false.</returns>
        public bool IsEnemy(ushort lamb)
        {
            return EmpireReports[lamb].Relation == PlayerRelation.Enemy;
        }

        /// <summary>
        /// Load: constructor to load EmpireData from an XmlNode representation.
        /// </summary>
        /// <param name="node">An XmlNode containing a EmpireData representation (from a save file).</param>
        public EmpireData(XmlNode node)
        {
            Initialize();
            XmlNode mainNode = node.FirstChild;
            XmlNode subNode;
            while (mainNode != null)
            {
                switch (mainNode.Name.ToLower())
                {
                    case "id":
                        empireId = ushort.Parse(mainNode.FirstChild.Value, System.Globalization.NumberStyles.HexNumber);
                        break;
                        
                    case "fleetcounter":
                        fleetCounter = long.Parse(mainNode.FirstChild.Value, System.Globalization.CultureInfo.InvariantCulture);
                        break;
                        
                    case "designcounter":
                        designCounter = long.Parse(mainNode.FirstChild.Value, System.Globalization.CultureInfo.InvariantCulture);
                        break;
                        
                    case "turnyear":
                        TurnYear = int.Parse(mainNode.FirstChild.Value, System.Globalization.CultureInfo.InvariantCulture);
                        break;
                        
                    case "turnsubmitted":
                        TurnSubmitted = bool.Parse(mainNode.FirstChild.Value);
                        break;
                        
                    case "lastturnsubmitted":
                        LastTurnSubmitted = int.Parse(mainNode.FirstChild.Value, System.Globalization.CultureInfo.InvariantCulture);
                        break;
                        
                    case "race":
                        race = new Race();
                        Race.LoadRaceFromXml(mainNode);
                        break;
                        
                    case "research":
                        subNode = mainNode.SelectSingleNode("Budget");
                        ResearchBudget = int.Parse(subNode.FirstChild.Value, System.Globalization.CultureInfo.InvariantCulture);
                        subNode = mainNode.SelectSingleNode("AttainedLevels");
                        ResearchLevels = new TechLevel(subNode);
                        subNode = mainNode.SelectSingleNode("SpentResources");
                        ResearchResources = new TechLevel(subNode);
                        subNode = mainNode.SelectSingleNode("Topics");
                        ResearchTopics = new TechLevel(subNode);
                        break;
                        
                    case "starreports":
                        subNode = mainNode.FirstChild;
                        while (subNode != null)
                        {
                            StarIntel report = new StarIntel(subNode);
                            StarReports.Add(report.Name, report);
                            subNode = subNode.NextSibling;
                        }
                        break;
                        
                    case "ownedstars":
                        subNode = mainNode.FirstChild;
                        while (subNode != null)
                        {
                            Star star = new Star(subNode);
                            OwnedStars.Add(star);
                            subNode = subNode.NextSibling;
                        }
                        break;
                        
                    case "fleetreports":
                        subNode = mainNode.FirstChild;
                        while (subNode != null)
                        {
                            FleetIntel report = new FleetIntel(subNode);
                            FleetReports.Add(report.Key, report);
                            subNode = subNode.NextSibling;
                        }
                        break;
                        
                    case "ownedfleets":
                        subNode = mainNode.FirstChild;
                        while (subNode != null)
                        {
                            Fleet fleet = new Fleet(subNode);
                            OwnedFleets.Add(fleet);
                            subNode = subNode.NextSibling;
                        }
                        break;
                        
                    case "otherempires":
                        subNode = mainNode.FirstChild;
                        while (subNode != null)
                        {
                            EmpireIntel report = new EmpireIntel(subNode);
                            EmpireReports.Add(report.Id, report);
                            subNode = subNode.NextSibling;
                        }
                        break;
                        
                    case "battleplan":
                        BattlePlan plan = new BattlePlan(mainNode);
                        BattlePlans[plan.Name] = plan;
                        break; 
                        
                    case "availablecomponents":
                        subNode = mainNode.FirstChild;
                        while (subNode != null)
                        { 
                            AvailableComponents.Add(new Component(subNode));
                            subNode = subNode.NextSibling;
                        }
                        break;
                        
                    case "designs":
                        subNode = mainNode.FirstChild;
                        while (subNode != null)
                        {
                            ShipDesign design = new ShipDesign(subNode);
                            Designs.Add(design.Key, design);
                            
                            subNode = subNode.NextSibling;
                        }
                        break;
                        
                    case "battlereport":
                        BattleReport battle = new BattleReport(mainNode);
                        BattleReports.Add(battle);
                        break;
                }

                // If no orders have ever been turned in then ensure battle plans contain at least the default
                if (BattlePlans.Count == 0)
                {
                    BattlePlans.Add("Default", new BattlePlan());
                }

                mainNode = mainNode.NextSibling;
            }
            
            LinkReferences();
        }

        /// <summary>
        /// Save: Generate an XmlElement representation of the EmpireData.
        /// </summary>
        /// <param name="xmldoc">The parent XmlDocument.</param>
        /// <returns>An XmlElement representing the EmpireData (to be written to file).</returns>
        public XmlElement ToXml(XmlDocument xmldoc)
        {
            XmlElement xmlelEmpireData = xmldoc.CreateElement("EmpireData");
            
            Global.SaveData(xmldoc, xmlelEmpireData, "Id", empireId.ToString("X"));
                        
            Global.SaveData(xmldoc, xmlelEmpireData, "FleetCounter", fleetCounter.ToString(System.Globalization.CultureInfo.InvariantCulture));
            Global.SaveData(xmldoc, xmlelEmpireData, "DesignCounter", designCounter.ToString(System.Globalization.CultureInfo.InvariantCulture));
            
            Global.SaveData(xmldoc, xmlelEmpireData, "TurnYear", TurnYear.ToString(System.Globalization.CultureInfo.InvariantCulture));
            Global.SaveData(xmldoc, xmlelEmpireData, "TurnSubmitted", TurnSubmitted.ToString(System.Globalization.CultureInfo.InvariantCulture));
            Global.SaveData(xmldoc, xmlelEmpireData, "LastTurnSubmitted", LastTurnSubmitted.ToString(System.Globalization.CultureInfo.InvariantCulture));
            
            xmlelEmpireData.AppendChild(race.ToXml(xmldoc));
            
            XmlElement xmlelResearch = xmldoc.CreateElement("Research");
            Global.SaveData(xmldoc, xmlelResearch, "Budget", ResearchBudget.ToString(System.Globalization.CultureInfo.InvariantCulture));            
            xmlelResearch.AppendChild(ResearchLevels.ToXml(xmldoc, "AttainedLevels"));
            xmlelResearch.AppendChild(ResearchResources.ToXml(xmldoc, "SpentResources"));
            xmlelResearch.AppendChild(ResearchTopics.ToXml(xmldoc, "Topics"));            
            xmlelEmpireData.AppendChild(xmlelResearch);
            
            // Available Components
            XmlElement xmlelAvaiableComponents = xmldoc.CreateElement("AvailableComponents");
            foreach (Component component in AvailableComponents.Values)
            {
                xmlelAvaiableComponents.AppendChild(component.ToXml(xmldoc));
            }
            xmlelEmpireData.AppendChild(xmlelAvaiableComponents);
            
            // Own Designs
            XmlElement xmlelDesigns = xmldoc.CreateElement("Designs");
            foreach (ShipDesign design in Designs.Values)
            {
                xmlelDesigns.AppendChild(design.ToXml(xmldoc));                                             
            }            
            xmlelEmpireData.AppendChild(xmlelDesigns);
            
            XmlElement xmlelStarReports = xmldoc.CreateElement("StarReports");            
            foreach (StarIntel report in StarReports.Values)
            {
                xmlelStarReports.AppendChild(report.ToXml(xmldoc));    
            }
            xmlelEmpireData.AppendChild(xmlelStarReports);
            
            XmlElement xmlelOwnedStars = xmldoc.CreateElement("OwnedStars");            
            foreach (Star star in OwnedStars.Values)
            {
                xmlelOwnedStars.AppendChild(star.ToXml(xmldoc));    
            }
            xmlelEmpireData.AppendChild(xmlelOwnedStars);
            
            XmlElement xmlelFleetReports = xmldoc.CreateElement("FleetReports");            
            foreach (FleetIntel report in FleetReports.Values)
            {
                if (report.Composition.Count > 0)
                {
                    xmlelFleetReports.AppendChild(report.ToXml(xmldoc));
                }
                else
                {
                    // Game crashes if it tries to write out a fleet report for a fleet with no ships. 
                    // This has been added to avoid the crash, but still let us know if zero ship fleets get this far, so we can find the cause.
                    // Dan 04 May 17 - this is triggered after a battle (and each turn there after) in Rev# 871
                    // Dan 04 May 17 - I think I fixed this with Rev# 872 by updating the attacker's fleet reports after combat.
                    Report.Error("EmpireData.ToXml(): Fleet " + report.Name + " contains no ships.");
                }
            }
            xmlelEmpireData.AppendChild(xmlelFleetReports);
            
            XmlElement xmlelOnedFleets = xmldoc.CreateElement("OwnedFleets");            
            foreach (Fleet fleet in OwnedFleets.Values)
            {
                xmlelOnedFleets.AppendChild(fleet.ToXml(xmldoc));    
            }
            xmlelEmpireData.AppendChild(xmlelOnedFleets);
            
            XmlElement xmlelEnemyIntel = xmldoc.CreateElement("OtherEmpires");            
            foreach (EmpireIntel report in EmpireReports.Values)
            {
                xmlelEnemyIntel.AppendChild(report.ToXml(xmldoc));    
            }
            xmlelEmpireData.AppendChild(xmlelEnemyIntel);
            
            foreach (string key in BattlePlans.Keys)
            {
                xmlelEmpireData.AppendChild(BattlePlans[key].ToXml(xmldoc));
            }
            
            // Battles 
            if (BattleReports.Count > 0)
            {
                foreach (BattleReport battle in BattleReports)
                {
                    xmlelEmpireData.AppendChild(battle.ToXml(xmldoc));
                }
            }
            
            return xmlelEmpireData;
        }
        
        public void Clear()
        {
            TurnYear = Global.StartingYear;
        
            Race = new Race();
            
            ResearchBudget = 10;
            ResearchLevels          = new TechLevel();
            ResearchResources       = new TechLevel();
            ResearchTopics          = new TechLevel();
            
            AvailableComponents     = new RaceComponents();
            Designs                 = new Dictionary<long, ShipDesign>();
            
            OwnedStars.Clear();
            StarReports.Clear();
            OwnedFleets.Clear();
            FleetReports.Clear();
            
            EmpireReports.Clear();
            
            BattlePlans.Clear();
            BattleReports.Clear();
        }
        
        
        /// <summary>
        /// Adds a new fleet to this empire. Generates an appropriate report.
        /// </summary>
        /// <param name="fleet">Fleet to add.</param>
        /// <returns>False if the fleet already exists for this empire.</returns>
        public bool AddOrUpdateFleet(Fleet fleet)
        {
            if (OwnedFleets.ContainsKey(fleet.Key))
            {
                FleetReports[fleet.Key].Update(fleet, ScanLevel.Owned, TurnYear);
                return false;
            }
            
            OwnedFleets.Add(fleet);
            
            if (FleetReports.ContainsKey(fleet.Key))
            {
                FleetReports[fleet.Key].Update(fleet, ScanLevel.Owned, TurnYear);
            }
            else
            {
                FleetReports.Add(fleet.Key, fleet.GenerateReport(ScanLevel.Owned, TurnYear));
            }
            
            return true;
        }
        
        
        /// <summary>
        /// Creates a brand new Fleet at the position of
        /// an already existing one.
        /// </summary>
        /// <param name="existing">Fleet from which to take a position.</param>
        /// <returns></returns>
        public Fleet MakeNewFleet(Fleet existing)
        {
            return MakeNewFleet(existing, GetNextFleetKey());
        }


        /// <summary>
        /// Creates a brand new Fleet with a given key at the position of an already existing one.
        /// </summary>
        /// <remarks>
        /// Used when the key was chosen elsewhere: a split ordered in the client names its new
        /// fleet, so that the server makes the same fleet and later orders can refer to it.
        /// The fleet counter moves past the key so it is not handed out again.
        /// </remarks>
        /// <param name="existing">Fleet from which to take a position.</param>
        /// <param name="newKey">Key for the new fleet; must belong to this empire.</param>
        public Fleet MakeNewFleet(Fleet existing, long newKey)
        {
            if (newKey.Id() > fleetCounter)
            {
                fleetCounter = newKey.Id();
            }

            Fleet newFleet = new Fleet(newKey);

            newFleet.Type = ItemType.Fleet;

            // Have one waypoint to reflect the fleet's current position and the
            // planet it is in orbit around.
            Waypoint w = new Waypoint();
            w.Position = existing.Waypoints[0].Position;
            w.Destination = existing.Waypoints[0].Destination;
            w.WarpFactor = 0;

            newFleet.Waypoints.Add(w);

            // Inititialise the fleet elements that come from the star.

            newFleet.Position = existing.Position;
            newFleet.InOrbit = existing.InOrbit;

            newFleet.Name = "New Fleet #" + newFleet.Id;

            return newFleet;
        }
        
        
        /// <summary>
        /// Removes an existing fleet from this empire. Deletes appropriate report.
        /// </summary>
        /// <param name="fleet">Fleet to remove.</param>
        /// <returns>False if empire does not own the fleet.</returns>
        public bool RemoveFleet(Fleet fleet)
        {
            return RemoveFleet(fleet.Key);                    
        }
        
        
        /// <summary>
        /// Removes an existing fleet from this empire. Deletes appropriate report.
        /// </summary>
        /// <param name="fleet">Fleet Key to remove.</param>
        /// <returns>False if empire does not own the fleet.</returns>
        public bool RemoveFleet(long fleetKey)
        {
            if (!OwnedFleets.ContainsKey(fleetKey))
            {
                return false;
            }

            OwnedFleets.Remove(fleetKey);            
            FleetReports.Remove(fleetKey);
            
            return true;
        }
        
        
        /// <summary>
        /// Iterates through all Mappables in this Empire, in order.
        /// </summary>
        /// <returns>An enumerator containing all Mappables belonging to this empire.</returns>
        public IEnumerable<Mappable> IterateAllMappables()
        {
            return OwnedFleets.Values.Select(fleet => fleet as Mappable).Concat(OwnedStars.Values.Select(star => star as Mappable));
        }


        /// <summary>
        /// The best planetary scanner this empire can build: the longest normal range, then
        /// the longest penetrating range. Components the race's traits bar are skipped (no
        /// Snoopers for No Advanced Scanners). Null if there is none: Alternate Reality races
        /// can't build planetary scanners.
        /// </summary>
        public Component BestPlanetaryScanner()
        {
            Component best = null;
            Scanner bestRanges = null;

            foreach (Component component in AvailableComponents.Values)
            {
                if (component.Type != ItemType.PlanetaryInstallations || !component.Properties.ContainsKey("Scanner"))
                {
                    continue;
                }

                if (!RaceComponents.IsAvailableTo(component, Race))
                {
                    continue;
                }

                Scanner ranges = component.Properties["Scanner"] as Scanner;
                if (best == null ||
                    ranges.NormalScan > bestRanges.NormalScan ||
                    (ranges.NormalScan == bestRanges.NormalScan && ranges.PenetratingScan > bestRanges.PenetratingScan))
                {
                    best = component;
                    bestRanges = ranges;
                }
            }

            return best;
        }


        /// <summary>
        /// How far one of this empire's planets or fleets scans with normal (non-penetrating)
        /// scanners, in ly, by the Stars! rules for the race's traits. A planet or fleet holds
        /// its scanners' own figures; this applies the traits to them, so the server's scan
        /// and the client's red circle agree.
        /// </summary>
        /// <remarks>
        /// As in the original game and FreeStars (Planet::GetScanSpace,
        /// Fleet::GetScanSpace): a fleet scans as far as its best ship, and a planet as far as
        /// its planetary scanner. No Advanced Scanners doubles both. An Alternate Reality planet
        /// has no planetary scanner and scans by its starbase instead (see StarbaseScanRange),
        /// where No Advanced Scanners has a smaller factor of its own.
        /// </remarks>
        /// <param name="scanner">A Star or a Fleet of this empire's.</param>
        public int NormalScanRange(Mappable scanner)
        {
            Star star = scanner as Star;
            if (star != null)
            {
                if (Race.HasTrait("AR"))
                {
                    return StarbaseScanRange(star, false);
                }

                return WithNoAdvancedScanners(star.ScanRange);
            }

            Fleet fleet = scanner as Fleet;
            return fleet == null ? 0 : WithNoAdvancedScanners(fleet.ScanRange);
        }


        /// <summary>
        /// How far one of this empire's planets or fleets scans with penetrating scanners,
        /// in ly: what explores planets. No trait changes it, except that an Alternate Reality
        /// planet penetrates by its starbase, and only without No Advanced Scanners (see
        /// StarbaseScanRange).
        /// </summary>
        /// <param name="scanner">A Star or a Fleet of this empire's.</param>
        public int PenetratingScanRange(Mappable scanner)
        {
            Star star = scanner as Star;
            if (star != null)
            {
                return Race.HasTrait("AR") ? StarbaseScanRange(star, true) : star.PenScanRange;
            }

            Fleet fleet = scanner as Fleet;
            return fleet == null ? 0 : fleet.PenScanRange;
        }


        /// <summary>
        /// A ship design's normal scanner range as this empire's ships scan with it: doubled
        /// for No Advanced Scanners. Stars!'s ship designer shows this for your own designs.
        /// </summary>
        public int NormalScanRange(ShipDesign design)
        {
            return WithNoAdvancedScanners(design.ScanRangeNormal);
        }


        /// <summary>
        /// A ship design's penetrating scanner range: no trait changes it.
        /// </summary>
        public int PenetratingScanRange(ShipDesign design)
        {
            return design.ScanRangePenetrating;
        }


        /// <summary>
        /// No Advanced Scanners multiplies normal scanner ranges by this, ships' and planets'.
        /// </summary>
        public const int NoAdvancedScannersRangeFactor = 2;

        /// <summary>
        /// ... but an Alternate Reality planet's starbase range by this many thousandths
        /// (about the square root of 2, the original game's figure).
        /// </summary>
        public const int NoAdvancedScannersStarbaseRangePerMille = 1412;

        private int WithNoAdvancedScanners(int range)
        {
            return Race.HasTrait("NAS") ? range * NoAdvancedScannersRangeFactor : range;
        }

        /// <summary>
        /// The starbase hulls whose built-in Alternate Reality scanner also penetrates (Stars!'s
        /// "super stations"; FreeStars' PenScanHullType SuperStation).
        /// </summary>
        private static readonly string[] PenetratingStarbaseHulls = { "Ultra Station", "Death Star" };

        /// <summary>
        /// What one of this empire's planets scans by its starbase. Only Alternate Reality
        /// starbases scan, having no planetary scanners: any starbase hull scans the square root
        /// of a tenth of the planet's population (rounded down), and an Ultra Station or a Death
        /// Star penetrates half that far. With No Advanced Scanners the normal range is 1.412
        /// times that, rounded down, and there's no penetrating range.
        /// </summary>
        /// <remarks>
        /// The original game's planet scanner range: the square root of ten times the population in
        /// hundreds; half that penetrating with a starbase hull after the Space Station; with
        /// No Advanced Scanners times 1412 / 1000 and nothing penetrating. FreeStars agrees
        /// (the AR trait's BuiltInScan) except that it doubles the range for NAS, as for any
        /// planet. The original doesn't look for a starbase, because an Alternate Reality
        /// planet has no people without one; Nova doesn't kill them, so it checks here.
        /// </remarks>
        private int StarbaseScanRange(Star star, bool penetrating)
        {
            if (star.Starbase == null || star.Colonists <= 0 || !Race.HasTrait("AR"))
            {
                return 0;
            }

            // Integer division first gives the same whole number of light years.
            int range = (int)Math.Sqrt(star.Colonists / 10);

            if (Race.HasTrait("NAS"))
            {
                return penetrating ? 0 : range * NoAdvancedScannersStarbaseRangePerMille / 1000;
            }

            if (!penetrating)
            {
                return range;
            }

            bool penetratingHull = star.Starbase.Composition.Values.Any(
                token => token.Design != null && token.Design.Blueprint != null
                         && PenetratingStarbaseHulls.Contains(token.Design.Blueprint.Name));

            return penetratingHull ? range / 2 : 0;
        }
        
        
        /// <summary>
        /// When state is loaded from file, objects may contain references to other objects.
        /// As these may be loaded in any order (or be cross linked) it is necessary to tidy
        /// up these references once the state is fully loaded and all objects exist.
        /// In most cases a placeholder object has been created with the Key set from the file,
        /// and we need to find the actual reference using this Key.
        /// Objects can't do this themselves as they don't have access to the state data, 
        /// so we do it here.
        /// </summary>
        private void LinkReferences()
        {
            AllComponents allComponents = new AllComponents();

            // Designs whose hull figures were out of date, and by how much their armor changed.
            HashSet<long> refreshedDesigns = new HashSet<long>();
            Dictionary<long, double> armorScale = new Dictionary<long, double>();

            // HullModule reference to a component
            foreach (ShipDesign design in Designs.Values)
            {
                foreach (HullModule module in design.Hull.Modules)
                {
                    if (module.AllocatedComponent != null && module.AllocatedComponent.Name != null)
                    {
                        module.AllocatedComponent = allComponents.Fetch(module.AllocatedComponent.Name);
                    }
                }

                design.Update();

                // The hull's figures are saved in the design, so bring them up to date with
                // components.xml (the parts were just looked up by name).
                int oldArmor = design.Armor;
                if (design.RefreshHull(allComponents))
                {
                    design.Update();
                    refreshedDesigns.Add(design.Key);
                    if (oldArmor > 0 && design.Armor != oldArmor)
                    {
                        armorScale[design.Key] = (double)design.Armor / oldArmor;
                    }
                }

                if (design.Id >= designCounter)
                {
                    designCounter = design.Id + 1;
                }
            }
            
            // Link enemy designs too
            foreach (EmpireIntel enemy in EmpireReports.Values)
            {
                foreach (ShipDesign design in enemy.Designs.Values)
                {
                    foreach (HullModule module in design.Hull.Modules)
                    {
                        if (module.AllocatedComponent != null && module.AllocatedComponent.Name != null)
                        {
                            module.AllocatedComponent = allComponents.Fetch(module.AllocatedComponent.Name);
                        }
                    }

                    design.RefreshHull(allComponents);
                    design.Update();
                }
            }
            
            // Fleet reference to Star
            foreach (Fleet fleet in OwnedFleets.Values)
            {
                if (fleet.InOrbit != null)
                {
                    if (StarReports[fleet.InOrbit.Name].Owner == fleet.Owner)
                    {
                        fleet.InOrbit = OwnedStars[fleet.InOrbit.Name];
                    }
                    else
                    {
                        fleet.InOrbit = StarReports[fleet.InOrbit.Name];
                    }
                }
                
                // Ship reference to Design
                bool refreshed = false;
                foreach (ShipToken token in fleet.Composition.Values)
                {
                    token.Design = Designs[token.Design.Key];

                    // Ships built to a design whose hull was just brought up to date keep the
                    // same share of their armor (an undamaged ship stays undamaged).
                    double scale;
                    if (armorScale.TryGetValue(token.Design.Key, out scale))
                    {
                        token.Armor *= scale;
                    }
                    refreshed |= refreshedDesigns.Contains(token.Design.Key);
                }

                // A smaller fuel tank can't hold what the old one did.
                if (refreshed && fleet.FuelAvailable > fleet.TotalFuelCapacity)
                {
                    fleet.FuelAvailable = fleet.TotalFuelCapacity;
                }
            }
            
            // Set designs in any Battle Reports
            foreach (BattleReport battle in BattleReports)
            {
                foreach (Stack stack in battle.Stacks.Values)
                {
                    if (stack.Owner == empireId)
                    {
                        stack.Token.Design = Designs[stack.Token.Key];
                    }
                    else
                    {
                        stack.Token.Design = EmpireReports[stack.Owner].Designs[stack.Token.Key];
                    }
                }
            }
            
            // Link reports to Designs to get accurate data.
            foreach (FleetIntel report in FleetReports.Values)
            {
                foreach (ShipToken token in report.Composition.Values)
                {
                    if (report.Owner == Id)
                    {
                        token.Design = Designs[token.Design.Key];
                    }
                    else
                    {
                        token.Design = EmpireReports[report.Owner].Designs[token.Design.Key];
                    }
                }   
            }
            
            // Link Star Races and Starbases
            foreach (Star star in OwnedStars.Values)
            {
                if (star.Owner == Id)
                {
                    star.ThisRace = Race;
                }
                else
                {
                    star.ThisRace = null;
                }

                if (star.Starbase != null)
                {
                    star.Starbase = OwnedFleets[star.Starbase.Key];        
                }
            }    
        }
    }
}


