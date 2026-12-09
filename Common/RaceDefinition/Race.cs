#region Copyright Notice
// ============================================================================
// Copyright (C) 2008 Ken Reed
// Copyright (C) 2009, 2010, 2011, 2012 The Stars-Nova Project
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
// ===========================================================================
#endregion

namespace Nova.Common
{
    using System;
    using System.Collections.Generic;
    using System.IO;
    using System.Xml;

    using Nova.Common.RaceDefinition;

    /// <summary>
    /// This Class defines all the parameters that define the characteristics of a
    /// race. These values are all set in the race designer. This object also manages
    /// the loading and saving of race data to a file.
    /// </summary>
    [Serializable]
    public class Race
    {
        public EnvironmentTolerance GravityTolerance        = new GravityTolerance();
        public EnvironmentTolerance RadiationTolerance      = new RadiationTolerance();
        public EnvironmentTolerance TemperatureTolerance    = new TemperatureTolerance();

        public TechLevel ResearchCosts = new TechLevel(0);

        public RacialTraits Traits = new RacialTraits(); // Collection of all the race's traits, including the primary.

        public string PluralName;
        public string Name;
        public string Password;
        public RaceIcon Icon = new RaceIcon();

        // These parameters affect the production rate of each star (used in the
        // Star class Update method).
        public int FactoryBuildCost;        // defined in the Race Designer as the amount of Resourcesrequired to build one factory
        public int ColonistsPerResource;
        public int FactoryProduction;    // defined in the Race Designer as the amount of resources produced by 10 factories
        public int OperableFactories;

        public int MineBuildCost;
        public int MineProductionRate;   // defined in the Race Designer as the amount of minerals (kT) mined by every 10 mines
        public int OperableMines;

        public string LeftoverPointTarget;

        // Growth goes from 3 to 20 and is not normalized here.
        public double GrowthRate;

        // required for searializable class
        public Race() 
        { 
        }

        /// <summary>
        /// Constructor for Race. 
        /// Reads all the race data in from an xml formatted save file.
        /// </summary>
        /// <param name="fileName">A nova save file containing a race.</param>
        public Race(string fileName)
        {
            XmlDocument xmldoc = new XmlDocument();
            bool waitForFile = false;
            double waitTime = 0; // seconds
            do
            {
                try
                {
                    using (FileStream fileStream = new FileStream(fileName, FileMode.Open, FileAccess.Read))
                    {
                        xmldoc.Load(fileName);
                        XmlNode xmlnode = xmldoc.DocumentElement;
                        LoadRaceFromXml(xmlnode);
                    }
                    waitForFile = false;
                }
                catch (System.IO.IOException)
                {
                    // IOException. Is the file locked? Try waiting.
                    if (waitTime < Global.TotalFileWaitTime)
                    {
                        waitForFile = true;
                        System.Threading.Thread.Sleep(Global.FileWaitRetryTime);
                        waitTime += 0.1;
                    }
                    else
                    {
                        // Give up, maybe something else is wrong?
                        throw;
                    }
                }
            } 
            while (waitForFile);
        }


        
        /// <summary>
        /// Calculate this race's Habitability for a given star.
        /// </summary>
        /// <param name="star">The star for which the Habitability is being determined.</param>
        /// <returns>The normalized habitability of the star, in the range -0.45 to +1.0.</returns>
        /// <remarks>
        /// A thin wrapper over HabitabilityPercent, the whole-number calculation Stars! itself
        /// uses, so that growth, capacity and race advantage points all agree with each other
        /// and with the original game.
        /// </remarks>
        public double HabValue(Star star)
        {
            int[] env = new int[3];
            env[0] = star.Gravity;
            env[1] = star.Temperature;
            env[2] = star.Radiation;

            return HabitabilityPercent(env) / 100.0;
        }

        /// <summary>
        /// Habitability of a planet for this race as a whole percentage, from -45 to 100.
        /// </summary>
        /// <param name="env">The planet's environment in internal bar clicks (0..100),
        /// indexed [gravity, temperature, radiation].</param>
        /// <returns>
        /// 100 for an ideal planet. Negative when any axis lies outside the race's range:
        /// minus the clicks outside, counting at most 15 per axis.
        /// </returns>
        /// <remarks>
        /// Each habitable axis scores 0..100 by how near the planet sits to the race's ideal,
        /// measured against the half of the range the planet is in (an immune axis scores 100).
        /// The result is the root-mean-square of the three scores, cut down further for every
        /// axis that lies more than halfway from the ideal to the edge.
        ///
        /// The arithmetic is whole numbers with truncating division on purpose. The same
        /// routine drives race advantage points, and the standard races only reach their
        /// published totals when it rounds the way the original game does (see
        /// RaceAdvantagePointCalculatorTest). Its results were checked against the original
        /// game's routine; the code is Nova's own.
        /// </remarks>
        public int HabitabilityPercent(int[] env)
        {
            const int MaxRedPenaltyPerAxis = 15;

            int sumOfSquares = 0;   // each habitable axis adds score * score
            int redPenalty = 0;     // clicks outside the range, capped per axis
            int edgeFactor = 10000; // in 1/10000ths; shrinks for axes past halfway to the edge

            for (int axis = 0; axis < 3; axis++)
            {
                if (IsImmune(axis))
                {
                    sumOfSquares += 100 * 100;
                    continue;
                }

                int value = env[axis];
                int low = LowerHab(axis);
                int high = UpperHab(axis);

                if (value < low || value > high)
                {
                    int clicksOutside = value < low ? low - value : value - high;
                    redPenalty += Math.Min(clicksOutside, MaxRedPenaltyPerAxis);
                    continue;
                }

                // Distance from the ideal, as a share of the ideal-to-edge distance on the
                // side of the range the planet is on.
                int centre = CenterHab(axis);
                int offset = Math.Abs(value - centre);
                int reach = value < centre ? centre - low : high - centre;

                int score = reach == 0 ? 0 : 100 - (offset * 100 / reach);
                sumOfSquares += score * score;

                // Past the halfway mark, scale the final result down in proportion.
                int pastHalfway = (2 * offset) - reach;
                if (pastHalfway > 0 && reach > 0)
                {
                    edgeFactor = edgeFactor * ((2 * reach) - pastHalfway) / (2 * reach);
                }
            }

            if (redPenalty > 0)
            {
                return -redPenalty;
            }

            // Root-mean-square of the three scores, lifted by 0.9 before truncating.
            int rms = (int)(Math.Sqrt(sumOfSquares / 3.0) + 0.9);
            return rms * edgeFactor / 10000;
        }

        /// <summary>
        /// Calculate this race's Habitability for a given star report.
        /// </summary>
        /// <param name="report">The star report for which the Habitability is being determined.</param>
        /// <returns>The normalized habitability of the star, in the range -0.45 to +1.0.</returns>
        public double HabitalValue(StarIntel report)
        {
            Star star = new Star();
            star.Gravity = report.Gravity;
            star.Radiation = report.Radiation;
            star.Temperature = report.Temperature;
            
            return HabValue(star);
        }

        public virtual int GetAdvantagePoints()
        {
            RaceAdvantagePointCalculator calculator = new RaceAdvantagePointCalculator();
            return calculator.calculateAdvantagePoints(this);
        }

        public int GetLeftoverAdvantagePoints()
        {
            int advantagePoints = GetAdvantagePoints();
            advantagePoints = Math.Max(0, advantagePoints); // return Advantage Points only if >= 0
            advantagePoints = Math.Min(50, advantagePoints); // return not more than 50
            return advantagePoints;
        }

        
        /// <summary>
        /// Calculate the number of resources this race requires to construct a factory.
        /// </summary>
        /// <returns>The number of resources this race requires to construct a factory.</returns>
        public Resources GetFactoryResources()
        {
            int factoryBuildCostGerm = HasTrait("CF") ? 3 : 4;
            return new Resources(0, 0, factoryBuildCostGerm, FactoryBuildCost);
        }

        /// <summary>
        /// Calculate the number of resources this race requires to construct a mine.
        /// </summary>
        public Resources GetMineResources()
        {
            return new Resources(0, 0, 0, MineBuildCost);
        }

        /// <summary>
        /// Determine if this race has a given trait.
        /// </summary>
        /// <param name="trait">A string representing a primary or secondary trait. 
        /// See AllTraits.TraitKeys for examples.</param>
        /// <returns>true if this race has the given trait.</returns>
        public bool HasTrait(string trait)
        {
            if (trait == Traits.Primary)
            {
                return true;
            }

            if (Traits == null)
            {
                return false;
            }
            return this.Traits.Contains(trait);
        }

        /// <summary>
        /// The maximum planetary population for this race.
        /// </summary>
        public int MaxPopulation
        {
            get
            {
                int maxPop = Global.NominalMaximumPlanetaryPopulation;
                if (HasTrait("HE"))
                {
                    maxPop = (int)(maxPop * Global.PopulationFactorHyperExpansion);
                }
                if (HasTrait("JOAT"))
                { 
                    maxPop = (int)(maxPop * Global.PopulationFactorJackOfAllTrades);
                }
                if (HasTrait("OBRM")) 
                {
                    maxPop = (int)(maxPop * Global.PopulationFactorOnlyBasicRemoteMining);
                }
                return maxPop;
            }
        }

        /// <summary>
        /// Get the starting population for this race.
        /// </summary>
        /// <returns>The starting population.</returns>
        /// <remarks>
        /// TODO (priority 4) - Implement starting populations for races with two starting planets.
        /// </remarks>
        public int GetStartingPopulation()
        {
            int population = Global.StartingColonists;
            
            if (GameSettings.Data.AcceleratedStart)
            {
                population = Global.StartingColonistsAcceleratedBBS;
            }

            if (HasTrait("LSP"))
            {
                population = (int)(population * Global.LowStartingPopulationFactor);
            }

            return population;
        }

        // Quick and dirty way to clone a race but has the big advantage
        // of picking up XML changes automagically
        public Race Clone()
        {
            XmlDocument doc = new XmlDocument();
            XmlElement ele = ToXml(doc);
            Race ret = new Race();
            ret.LoadRaceFromXml(ele);
            return ret;
        }

        /// <summary>
        /// Save: Serialize this Race to an <see cref="XmlElement"/>.
        /// </summary>
        /// <param name="xmldoc">The parent <see cref="XmlDocument"/>.</param>
        /// <returns>An <see cref="XmlElement"/> representation of the Race.</returns>
        public XmlElement ToXml(XmlDocument xmldoc)
        {
            XmlElement xmlelRace = xmldoc.CreateElement("Race");

            xmlelRace.AppendChild(GravityTolerance.ToXml(xmldoc, "GravityTolerance"));
            xmlelRace.AppendChild(RadiationTolerance.ToXml(xmldoc, "RadiationTolerance"));
            xmlelRace.AppendChild(TemperatureTolerance.ToXml(xmldoc, "TemperatureTolerance"));
            // Tech
            xmlelRace.AppendChild(ResearchCosts.ToXml(xmldoc));

            // Type; // Primary Racial Trait.
            Global.SaveData(xmldoc, xmlelRace, "PRT", Traits.Primary.Code);
            // Traits
            foreach (TraitEntry trait in Traits)
            {
                if (AllTraits.Data.Primary.Contains(trait.Code))
                {
                    continue; // Skip the PRT, just add LRTs here.
                }
                Global.SaveData(xmldoc, xmlelRace, "LRT", trait.Code);
            }

            // MineBuildCost
            Global.SaveData(xmldoc, xmlelRace, "MineBuildCost", MineBuildCost.ToString(System.Globalization.CultureInfo.InvariantCulture));

            // Plural Name
            if (!string.IsNullOrEmpty(PluralName))
            {
                Global.SaveData(xmldoc, xmlelRace, "PluralName", PluralName);
            }
            // Name
            if (!string.IsNullOrEmpty(Name))
            {
                Global.SaveData(xmldoc, xmlelRace, "Name", Name);
            }
            // Password 
            if (!string.IsNullOrEmpty(Password))
            {
                Global.SaveData(xmldoc, xmlelRace, "Password", Password);
            }
            // RaceIconName
            if (!string.IsNullOrEmpty(Icon.Source))
            {
                Global.SaveData(xmldoc, xmlelRace, "RaceIconName", Icon.Source);
            }
            // Factory Build Cost
            Global.SaveData(xmldoc, xmlelRace, "FactoryBuildCost", FactoryBuildCost.ToString(System.Globalization.CultureInfo.InvariantCulture));
            // ColonistsPerResource
            Global.SaveData(xmldoc, xmlelRace, "ColonistsPerResource", ColonistsPerResource.ToString(System.Globalization.CultureInfo.InvariantCulture));
            // FactoryProduction
            Global.SaveData(xmldoc, xmlelRace, "FactoryProduction", FactoryProduction.ToString(System.Globalization.CultureInfo.InvariantCulture));
            // OperableFactories
            Global.SaveData(xmldoc, xmlelRace, "OperableFactories", OperableFactories.ToString(System.Globalization.CultureInfo.InvariantCulture));
            // MineProductionRate
            Global.SaveData(xmldoc, xmlelRace, "MineProductionRate", MineProductionRate.ToString(System.Globalization.CultureInfo.InvariantCulture));
            // OperableMines
            Global.SaveData(xmldoc, xmlelRace, "OperableMines", OperableMines.ToString(System.Globalization.CultureInfo.InvariantCulture));
            // MaxPopulation
            Global.SaveData(xmldoc, xmlelRace, "MaxPopulation", MaxPopulation.ToString(System.Globalization.CultureInfo.InvariantCulture));
            // GrowthRate
            Global.SaveData(xmldoc, xmlelRace, "GrowthRate", GrowthRate.ToString(System.Globalization.CultureInfo.InvariantCulture));

            // LeftoverPointTarget
            if ("".Equals(LeftoverPointTarget) || LeftoverPointTarget == null)
            {
                LeftoverPointTarget = "Surface minerals";
            }
            Global.SaveData(xmldoc, xmlelRace, "LeftoverPoints", LeftoverPointTarget.ToString(System.Globalization.CultureInfo.InvariantCulture));

            return xmlelRace;
        }

        /// <summary>
        /// Load a Race from an xml document.
        /// </summary>
        /// <param name="xmlnode">An XmlNode, see Race constructor for generation.</param>
        public void LoadRaceFromXml(XmlNode xmlnode)
        {
            while (xmlnode != null)
            {
                try
                {
                    switch (xmlnode.Name.ToLower())
                    {
                        case "root":
                            xmlnode = xmlnode.FirstChild;
                            continue;
                        case "race":
                            xmlnode = xmlnode.FirstChild;
                            continue;
                        case "gravitytolerance":
                            GravityTolerance.FromXml(xmlnode);
                            break;
                        case "radiationtolerance":
                            RadiationTolerance.FromXml(xmlnode);
                            break;
                        case "temperaturetolerance":
                            TemperatureTolerance.FromXml(xmlnode);
                            break;
                        case "tech":
                            ResearchCosts = new TechLevel(xmlnode);
                            break;

                        case "lrt":
                            Traits.Add(xmlnode.FirstChild.Value);
                            break;

                        case "minebuildcost":
                            MineBuildCost = int.Parse(xmlnode.FirstChild.Value, System.Globalization.CultureInfo.InvariantCulture);
                            break;
                        case "prt":
                            Traits.SetPrimary(xmlnode.FirstChild.Value);
                            break;
                        case "pluralname":
                            if (xmlnode.FirstChild != null)
                            {
                                PluralName = xmlnode.FirstChild.Value;
                            }
                            break;
                        case "name":
                            if (xmlnode.FirstChild != null)
                            {
                                Name = xmlnode.FirstChild.Value;
                            }
                            break;
                        case "password":
                            if (xmlnode.FirstChild != null)
                            {
                                Password = xmlnode.FirstChild.Value;
                            }
                            break;

                        // TODO (priority 5) - load the RaceIcon
                        case "raceiconname":
                            if (xmlnode.FirstChild != null)
                            {
                                Icon.Source = xmlnode.FirstChild.Value;
                            }
                            break;

                        case "factorybuildcost":
                            FactoryBuildCost = int.Parse(xmlnode.FirstChild.Value, System.Globalization.CultureInfo.InvariantCulture);
                            break;
                        case "colonistsperresource":
                            ColonistsPerResource = int.Parse(xmlnode.FirstChild.Value, System.Globalization.CultureInfo.InvariantCulture);
                            break;
                        case "factoryproduction":
                            FactoryProduction = int.Parse(xmlnode.FirstChild.Value, System.Globalization.CultureInfo.InvariantCulture);
                            break;
                        case "operablefactories":
                            OperableFactories = int.Parse(xmlnode.FirstChild.Value, System.Globalization.CultureInfo.InvariantCulture);
                            break;
                        case "mineproductionrate":
                            MineProductionRate = int.Parse(xmlnode.FirstChild.Value, System.Globalization.CultureInfo.InvariantCulture);
                            break;
                        case "operablemines":
                            OperableMines = int.Parse(xmlnode.FirstChild.Value, System.Globalization.CultureInfo.InvariantCulture);
                            break;
                        case "growthrate":
                            GrowthRate = int.Parse(xmlnode.FirstChild.Value, System.Globalization.CultureInfo.InvariantCulture);
                            break;
                        case "leftoverpoints":
                            this.LeftoverPointTarget = xmlnode.FirstChild.Value;
                            break;

                        default: break;
                    }
                }
                catch (Exception e)
                {
                    Report.FatalError(e.Message + "\n Details: \n" + e);
                }

                xmlnode = xmlnode.NextSibling;
            }

            // if an old version of the race file is loaded and there is no leftover point target then select standard leftover point target.
            if ("".Equals(LeftoverPointTarget) || LeftoverPointTarget == null)
            {
                this.LeftoverPointTarget = "Surface minerals";
            }
        }

        public int LowerHab(int habIndex)
        {
            switch (habIndex)
            {
                case 0:
                    return GravityTolerance.MinimumValue;
                case 1:
                    return TemperatureTolerance.MinimumValue;
                case 2:
                    return RadiationTolerance.MinimumValue;
            }
            return 0;
        }

        public int UpperHab(int habIndex)
        {
            switch (habIndex)
            {
                case 0:
                    return GravityTolerance.MaximumValue;
                case 1:
                    return TemperatureTolerance.MaximumValue;
                case 2:
                    return RadiationTolerance.MaximumValue;
            }
            return 0;
        }

        public int CenterHab(int habIndex)
        {
            switch (habIndex)
            {
                case 0:
                    return GravityTolerance.OptimumLevel;
                case 1:
                    return TemperatureTolerance.OptimumLevel;
                case 2:
                    return RadiationTolerance.OptimumLevel;
            }
            return 0;
        }

        public bool IsImmune(int habIndex)
        {
            switch (habIndex)
            {
                case 0:
                    return GravityTolerance.Immune;
                case 1:
                    return TemperatureTolerance.Immune;
                case 2:
                    return RadiationTolerance.Immune;
            }
            return false;
        }
    }
}
