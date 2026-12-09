#region Copyright Notice
// ============================================================================
// Copyright (C) 2011 The Stars-Nova Project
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

namespace Nova.Server.TurnSteps
{
    using System;
    using System.Collections.Generic;
    
    using Nova.Common;
    using Nova.Common.Components;
    
    /// <summary>
    /// Updates Stars, Manufacturing and Research.
    /// </summary>
    public class StarUpdateStep : ITurnStep
    {
        private ServerData serverState;
        private Manufacture manufacture;
        
        public StarUpdateStep()
        {
           
        }
        
        public void Process(ServerData serverState)
        {
            this.serverState = serverState;
            manufacture = new Manufacture(serverState);
            
            foreach (Star star in serverState.AllStars.Values)
            {
                // Resources recovered by Ultimate Recycling this year (ScrapTask).
                int scrapped = star.ScrappedResources;
                star.ScrappedResources = 0;

                if (star.Owner == Global.Nobody || star.Colonists == 0)
                {
                    continue;
                }

                star.UpdateMinerals();

                // According to the allocated budget submited, update star resources.
                // Note that this sets the allocation for research to zero for all stars
                // which have "contribute only leftover resources to research". This
                // makes those stars be handled after manufacturing.
                star.UpdateResearch(serverState.AllEmpires[star.Owner].ResearchBudget);
                star.UpdateResources();
                star.ResourcesOnHand.Energy += scrapped;

                ContributeAllocatedResearch(star);
                
                int initialPopulation = star.Colonists;
                star.UpdatePopulation(serverState.AllEmpires[star.Owner].Race);
                int finalPopulation = star.Colonists;
    
                if (finalPopulation < initialPopulation)
                {
                    int died = initialPopulation - finalPopulation;
                    Message message = new Message();
                    message.Audience = star.Owner;
                    message.Text = died.ToString(System.Globalization.CultureInfo.InvariantCulture)
                       + " of your colonists have been killed"
                       + " by the environment on " + star.Name;
                    serverState.AllMessages.Add(message);
                }
                
                manufacture.Items(star);
                
                ContributeLeftoverResearch(star);
                
                star.UpdateResearch(serverState.AllEmpires[star.Owner].ResearchBudget);
                star.UpdateResources();
            }

            RefitPlanetaryScanners();
        }

        /// <summary>
        /// Give every planet that has a scanner its owner's best planetary scanner, as in
        /// Stars!. Done each year, after research, so a newly researched scanner takes over at
        /// once and a game saved with a stale range puts itself right.
        /// </summary>
        private void RefitPlanetaryScanners()
        {
            foreach (Star star in serverState.AllStars.Values)
            {
                if (star.Owner == Global.Nobody || !star.HasScanner)
                {
                    continue;
                }

                // Before this was fixed, researching a planetary scanner renamed the scanner on
                // every planet, those without one too. Every planetary scanner reaches 50 ly
                // or more, so a named scanner with no range is one of those: it has none.
                if (star.ScanRange == 0)
                {
                    star.ScannerType = "None";
                    continue;
                }

                EmpireData owner = serverState.AllEmpires[star.Owner];
                Component best = owner.BestPlanetaryScanner();
                if (best != null)
                {
                    star.FitScanner(best);
                }
                else if (owner.Race.HasTrait("AR"))
                {
                    // Alternate Reality can't have a planetary scanner; its planets scan by
                    // their starbases (EmpireData.NormalScanRange). An AR homeworld from a
                    // game started before this was fixed still has the "Scoper 150" every
                    // homeworld was given, at 50 ly: take it away.
                    star.ScannerType = "None";
                    star.ScanRange = 0;
                    star.PenScanRange = 0;
                }
            }
        }

        /// <summary>
        /// Contributes allocated research from the star.
        /// </summary>
        /// <param name="race">Star's owner race.</param>
        /// <param name="star">Star to process.</param>
        /// <remarks>
        /// Note that stars which contribute only leftovers are not accounted for.
        /// </remarks>
        private void ContributeAllocatedResearch(Star star)
        {   
            if (star.Owner == Global.Nobody)
            {
                return;
            }

            EmpireData empire = serverState.AllEmpires[star.Owner];

            TechLevel targetAreas = empire.ResearchTopics;
            TechLevel.ResearchField targetArea = TechLevel.ResearchField.Energy; // default to Energy.
            
            // Find the first research priority
            // TODO: Implement a proper hierarchy of research ("next research field") system.
            foreach (TechLevel.ResearchField area in Enum.GetValues(typeof(TechLevel.ResearchField)))
            {
                if (targetAreas[area] == 1)
                {
                    targetArea = area;
                    break;        
                }
            }
            
            // Consume resources for research for added paranoia.
            empire.ResearchResources[targetArea] = empire.ResearchResources[targetArea] + star.ResearchAllocation;
            star.ResearchAllocation = 0;            
            
            while (true)
            {
                int cost = Research.Cost(targetArea, empire.Race, empire.ResearchLevels, empire.ResearchLevels[targetArea] + 1);
                
                if (empire.ResearchResources[targetArea] >= cost)
                {
                    TechLevelUp(targetArea, empire);
                }
                else
                {
                    break;
                }
            }
        }
        
        private void ContributeLeftoverResearch(Star star)
        {
            if (star.Owner == Global.Nobody)
            {
                return;
            }
            
            EmpireData empire = serverState.AllEmpires[star.Owner];
            
            TechLevel targetAreas = empire.ResearchTopics;
            TechLevel.ResearchField targetArea = TechLevel.ResearchField.Energy; // default to Energy.
            
            // Find the first research priority
            // TODO: Implement a proper hierarchy of research ("next research field") system.
            foreach (TechLevel.ResearchField area in Enum.GetValues(typeof(TechLevel.ResearchField)))
            {
                if (targetAreas[area] == 1)
                {
                    targetArea = area;
                    break;        
                }
            }
            
            // Consume resources for research for added paranoia.
            empire.ResearchResources[targetArea] = empire.ResearchResources[targetArea] + star.ResourcesOnHand.Energy;
            star.ResourcesOnHand.Energy = 0;
            
            while (true)
            {
                int cost = Research.Cost(targetArea, empire.Race, empire.ResearchLevels, empire.ResearchLevels[targetArea] + 1);
                
                if (empire.ResearchResources[targetArea] >= cost)
                {
                    TechLevelUp(targetArea, empire);
                }
                else
                {
                  break;
                }
            }
        }
        
        /// <summary>
        /// Report an update in tech level and any new components that have became
        /// available.
        /// </summary>
        private void TechLevelUp(TechLevel.ResearchField area, EmpireData empire)
        {
            TechLevel oldResearchLevel = empire.ResearchLevels.Clone();
            empire.ResearchLevels[area]++;
            TechLevel newResearchLevel = empire.ResearchLevels;
            
            Message techAdvanceMessage = new Message(
                empire.Id,
                "Your race has advanced to Tech Level " + empire.ResearchLevels[area] + " in the " + area.ToString() + " field",
                "TechAdvance",
                null);
            
            serverState.AllMessages.Add(techAdvanceMessage);

            AllComponents allComponents = new AllComponents();

            foreach (Component component in allComponents.GetAll.Values)
            {
                if (oldResearchLevel < component.RequiredTech && newResearchLevel >= component.RequiredTech)
                {
                    empire.AvailableComponents.Add(component);                    
                    Message newComponentMessage = null;
                    
                    if (component.Properties.ContainsKey("Scanner") &&
                        component.Type == ItemType.PlanetaryInstallations &&
                        RaceComponents.IsAvailableTo(component, empire.Race))
                    {
                        // RefitPlanetaryScanners fits it, once the year's research is done.
                        // (This used to rename the scanner only, leaving its range as it was,
                        // and it gave one to planets that had none.)
                        newComponentMessage = new Message(
                            empire.Id,
                            "All existing planetary scanners have been replaced by " + component.Name + " " + component.Type,
                            "NewComponentMessage",
                            null);
                    }
                    else
                    {
                        newComponentMessage = new Message(
                           empire.Id,
                           "You now have available the " + component.Name + " " + component.Type + " component",
                           "NewComponentMessage", // TODO (priority 4) - Is this used? Is it documented somewhere? Why a string and not an enum?
                           null);
                    }
                    serverState.AllMessages.Add(newComponentMessage);
                }
            }            
        }

    }
}
