using LmpCommon.Missions;

namespace LmpClient.Localization.Structures
{
    /// <summary>
    /// The page with the missions to begin with. The names are those of the missions, steps and ready ships (LmpCommon/Missions), and the words in braces stand for
    /// the keys of the player, see MissionKeys.
    /// </summary>
    public class FirstMissionText
    {
        public string Page { get; set; } = "Missions";
        public string Goals { get; set; } = "Goals";
        public string Progress { get; set; } = "{0} of {1}";
        public string DoneBy { get; set; } = "{0} ({1}, {2})";
        public string StepDone { get; set; } = "{0}: {1}. Done, {2} of {3}.";
        public string MissionDone { get; set; } = "{0}: {1}. The mission is done!";
        public string TakeShip { get; set; } = "Take the ready ship";
        public string TakeShipTooltip { get; set; } = "Opens it in the VAB. A craft that you have not saved there is saved first";
        public string OnlyAtHome { get; set; } = "You can take the ready ship from the space center.";
        public string HowToFly { get; set; } = "How to fly";
        public string HowToFlyText { get; set; } = "{nosedown} and {noseup} tip the nose, {noseleft} and {noseright} swing it to the sides, and {rollleft} and {rollright} roll the ship. {sas} holds the direction (SAS). A pilot of level 1 or higher also has two buttons left of the ball: Prograde holds the nose on the yellow circle, where you fly to, and Retrograde on the opposite. {full} is full throttle, {cutoff} stops the engine, and {stage} starts the next stage. {map} opens the map. Above the air, without an engine, {faster} makes time pass faster and {slower} slower.";
        public string NoShip { get; set; } = "The ready ship {0} is not in GameData/LunaMultiplayer/ReadyShips. Install the mod again.";
        public string Missing { get; set; } = "Still missing for this ship: {0}";
        public string MissingTechnologies { get; set; } = "technologies for {1} science in Research and Development ({0})";
        public string MissingResearch { get; set; } = "an upgraded Research and Development, because one of them costs {0} science";
        public string MissingParts { get; set; } = "parts that you buy in Research and Development ({0})";
        public string MissingPad { get; set; } = "an upgraded launch pad, because it weighs {0} tons";
        public string MissingVab { get; set; } = "an upgraded VAB, because it has {0} parts";
        public string MissingFunds { get; set; } = "money, because it costs {0} funds";
        public string Walk { get; set; } = "A walk at the space center";
        public string WalkWhat { get; set; } = "Here you learn how a kerbal walks and drives, and how you find each other.";
        public string WalkWho { get; set; } = "Both do the same. Whoever knows the game goes ahead.";
        public string BothOnFoot { get; set; } = "Both on foot at the same time";
        public string BothOnFootHow { get; set; } = "Each of you presses \"Walk around\" in the window Luna Multiplayer. You walk with {walkforward}, {walkleft}, {walkback} and {walkright}, and turn the view with the right mouse button.";
        public string DriveTogether { get; set; } = "Drive together";
        public string DriveTogetherHow { get; set; } = "Walk a little away from the launch pad and press \"Rover\" in the window Luna Multiplayer. A car with two seats stands beside you. Each of you clicks a seat with the right mouse button and presses Board. Drive with {drive}, steer with {steerleft} and {steerright}, and brake with {brakes}.";
        public string WalkScience { get; set; } = "Go to a building on foot or with the rover and get out. Click your kerbal with the right mouse button, press EVA Report and then the green button. Each place counts once and brings about 2: the launch pad, the runway, the VAB and all the other buildings. Share them between you.";
        public string PlacesOfOthers { get; set; } = "A place where another group was first brings nothing.";
        public string Science { get; set; } = "Science for the {0}";
        public string Hop { get; set; } = "First hop";
        public string HopWhat { get; set; } = "Your first flight together: up with a solid rocket, and down under parachutes.";
        public string HopWho { get; set; } = "One of you flies. The other one reads out the height and the speed. In a career one of the two kerbals must be a pilot, Jebediah or Valentina: only a pilot can turn on SAS.";
        public string LaunchTogether { get; set; } = "Launch with both aboard";
        public string LaunchTogetherHow { get; set; } = "One of you takes the ready ship and presses Launch. The other one presses \"Fly along\" beside the name of the first in the window Luna Multiplayer. When both are aboard, press {sas}, which keeps the ship straight (SAS), and then {stage}.";
        public string High { get; set; } = "5 km high";
        public string HighHow { get; set; } = "The rocket burns for about ten seconds. After that you fly on without an engine. Look at the height at the top of the screen.";
        public string HopHome { get; set; } = "When you fall again, press {stage}: the rocket drops off. Press {stage} once more for the parachutes. They open by themselves as soon as it is safe. On the ground, move the mouse to the height at the top and press Recover Vessel.";
        public string HopScience { get; set; } = "At the highest point press {one}: the upper pod and its instruments report. On the ground press {two} for the lower pod. Click the green button for each report. The science counts when you press Recover Vessel.";
        public string Space { get; set; } = "To space and home";
        public string SpaceWhat { get; set; } = "The air ends 70 km up, and space begins. This is the shortest way there and home again.";
        public string SpaceWho { get; set; } = "One of you flies. The other one watches the map and says when the engine must stop.";
        public string VeryHigh { get; set; } = "20 km high";
        public string VeryHighHow { get; set; } = "Press {full} for full throttle, {sas} for SAS and then {stage}. Fly straight up.";
        public string SpaceTogether { get; set; } = "In space with both aboard";
        public string SpaceTogetherHow { get; set; } = "Open the map with {map}. Ap is the highest point of your path. When it says about 80 km, turn off the engine with {cutoff}. You fly on up by yourselves.";
        public string SpaceHome { get; set; } = "While you are still high up, press {stage}: the tank drops off. Turn the wide end of the ship down, because the heat shield is there. About 10 km above the ground press {stage} again for the parachutes. They open by themselves as soon as it is safe. On the ground, Recover Vessel.";
        public string SpaceScience { get; set; } = "Press {one} on the way up between 20 and 70 km, and {two} above 70 km. Click the green button for each report. Each height counts for itself. The science counts when you recover the ship.";
        public string Orbit { get; set; } = "Once around Kerbin";
        public string OrbitWhat { get; set; } = "In an orbit you go around Kerbin again and again without an engine. Every longer journey begins there.";
        public string OrbitWho { get; set; } = "One of you flies. The other one reads out Ap and Pe from the map, the highest and the lowest point.";
        public string OrbitTogether { get; set; } = "In an orbit with both aboard";
        public string OrbitTogetherHow { get; set; } = "Launch as before. At 100 m/s tip the ship about 10 degrees to the east with {noseright}. From then on keep the nose on the yellow circle of the ball at the bottom, and the ship leans over more and more. When an engine is empty, press {stage}. If you come close to Ap too early, hold the nose above the circle. Stop with {cutoff} when Ap says 80 km. About a minute before you are up there, point the nose at the horizon in the east and press {full} until Pe says 70 km too. If you begin to fall before that, raise the nose above the horizon.";
        public string OrbitHome { get; set; } = "Turn the ship around, so that the engine points where you fly, and brake until Pe says 30 km. Press {stage} to drop the tank and turn the heat shield forwards. About 10 km above the ground press {stage} for the parachutes. They open by themselves as soon as it is safe. On the ground, Recover Vessel.";
        public string OrbitScience { get; set; } = "In the orbit burn forwards until Ap says 260 km. Up there, above 250 km, press {one}, and on the ground press {two}. Click the green button for each report. The science counts when you recover the ship.";
        public string SpaceWalk { get; set; } = "A walk in space";
        public string SpaceWalkWhat { get; set; } = "One of you leaves the ship and floats beside it, high above Kerbin.";
        public string SpaceWalkWho { get; set; } = "One goes outside. The other one stays at the controls and leaves the ship alone meanwhile.";
        public string GoOutside { get; set; } = "One of you is outside";
        public string GoOutsideHow { get; set; } = "Fly to an orbit and press {sas}. Then move the mouse over the picture of your kerbal at the bottom right and press EVA. In a career the Astronaut Complex must be upgraded first: click it at the space center with the right mouse button.";
        public string GetIn { get; set; } = "And inside again";
        public string GetInHow { get; set; } = "Hold on to the ladder at first. Whoever lets go flies with the jetpack: {jetpack} turns it on, and the keys for walking steer it. At the hatch press {board}.";
        public string SpaceWalkHome { get; set; } = "Fly home as after the first orbit: brake, drop the tank, heat shield forwards, parachutes.";
        public string Mun { get; set; } = "Around the Mun";
        public string MunWhat { get; set; } = "The Mun is the nearest other world. You fly around it and see its back.";
        public string MunWho { get; set; } = "One of you flies. The other one plans the way on the map.";
        public string MunTogether { get; set; } = "At the Mun with both aboard";
        public string MunTogetherHow { get; set; } = "From an orbit around Kerbin: open the map with {map}, click your path and press Add Maneuver. Pull the green handle until the path reaches the Mun, and move the whole node until you meet it. Point the nose at the blue mark on the ball and burn as long as it says beside the ball, one half of it before the node. In a career Mission Control and the Tracking Station must be upgraded first: click them at the space center with the right mouse button.";
        public string OrbitMun { get; set; } = "An orbit around the Mun";
        public string OrbitMunHow { get; set; } = "When you are closest to the Mun, point the engine where you fly and brake until the path closes around it.";
        public string MunHome { get; set; } = "Plan the way home like the way out: press Add Maneuver on your path around the Mun and pull the green handle until the path leads back to Kerbin. Move the node until Pe there says 35 km, and burn along the blue mark. Drop the tank with {stage} before the air begins, turn the heat shield forwards, and press {stage} for the parachutes about 10 km above the ground.";
        public string MunScience { get; set; } = "Press {one} when you are near the Mun but still above 60 km, and {two} in the orbit below 60 km. Click the green button for each report. The science counts when you recover the ship.";
        public string Docking { get; set; } = "Two ships dock";
        public string DockingWhat { get; set; } = "Two ships meet in an orbit and become one. Everything that is too big for one rocket is built this way.";
        public string DockingWho { get; set; } = "Each of you flies a ship. One keeps still at the end, and whoever knows the game flies the last meters.";
        public string TwoShips { get; set; } = "Two ships in orbit, one for each";
        public string TwoShipsHow { get; set; } = "Each of you flies a ready ship, and each ship needs a pilot: Jebediah for one, Valentina for the other. With the button Crew at the top of the VAB you leave the second seat empty. Fly to an orbit about 100 km high.";
        public string Dock { get; set; } = "Dock";
        public string DockHow { get; set; } = "On the map, click the other ship and press Set as Target. A lower orbit catches up with it, and a higher one waits for it. When you are close, click the speed above the ball until it says Target, and brake to 0. Fly the last 100 m with at most 1 m/s. {rcs} turns on the small thrusters (RCS): {forward} and {back} push forwards and backwards, and {left}, {right}, {up} and {down} to the sides. Point the docking ports at each other and touch.";
        public string ChangeShip { get; set; } = "A kerbal changes over";
        public string ChangeShipHow { get; set; } = "Click the hatch where the kerbal sits, press Transfer, and click a free seat in the other ship.";
        public string DockingHome { get; set; } = "Click a docking port with the right mouse button and press Undock. Back away 20 m with {rcs} and {back}: from there on each of you flies the ship with the own kerbal. Fly home as after the first orbit.";
        public string Station { get; set; } = "A small station";
        public string StationWhat { get; set; } = "A station stays in orbit, and you can visit it as often as you like.";
        public string StationWho { get; set; } = "One of you takes the station up. The other one follows with the ready ship of \"Two ships dock\".";
        public string StationInOrbit { get; set; } = "A station in orbit";
        public string StationInOrbitHow { get; set; } = "Take the ready ship and fly it to an orbit about 100 km high. It has no parachutes, because it stays up there. Whoever took it up stays aboard.";
        public string DockToStation { get; set; } = "A ship docks to it";
        public string DockToStationHow { get; set; } = "The second ship leaves a seat empty and docks at the front of the station, as you have done before.";
        public string StationTogether { get; set; } = "Both aboard the station";
        public string StationTogetherHow { get; set; } = "As soon as both ships are one, you are both aboard. The cabins have room for four.";
        public string StationHome { get; set; } = "Both take a seat in the second ship with Transfer. Press Undock at its docking port and fly home. The station stays.";
        public string MunLanding { get; set; } = "Landing on the Mun";
        public string MunLandingWhat { get; set; } = "The big goal: two kerbals walk on the Mun and come home again.";
        public string MunLandingWho { get; set; } = "One of you lands. The other one reads out the height and the speed. Then you both get out.";
        public string LandOnMunTogether { get; set; } = "Land with both aboard";
        public string LandOnMunTogetherHow { get; set; } = "From an orbit around the Mun, turn the engine where you fly, and brake. {legs} puts out the legs. Set the ship down with at most 3 m/s.";
        public string WalkOnMun { get; set; } = "Walk on the Mun";
        public string WalkOnMunHow { get; set; } = "Click the ladder with the right mouse button and press Extend Ladder. Then press EVA at the picture of your kerbal. {jetpack} turns on the jetpack.";
        public string FlagOnMun { get; set; } = "Plant a flag";
        public string FlagOnMunHow { get; set; } = "Stand still, click your own kerbal with the right mouse button and press Plant Flag.";
        public string MunLandingHome { get; set; } = "Get in with {board}. Take off, tip the ship to the east and fly to an orbit, and then home as after the trip around the Mun.";
        public string ComeHome { get; set; } = "Home safely";
        public string GrasshopperAbout { get; set; } = "Two pods with instruments, a small solid rocket and two parachutes. It flies a few kilometers high and comes down softly.";
        public string SkylarkAbout { get; set; } = "Two pods with a heat shield, and one engine that can be turned off. It reaches space and has fuel to spare.";
        public string SwiftAbout { get; set; } = "Two pods with a heat shield on two stages, and two small boosters. It reaches an orbit and has fuel for the way home.";
        public string GannetAbout { get; set; } = "Like the Swift, with a docking port at the front, small thrusters (RCS) and stronger boosters.";
        public string NestAbout { get; set; } = "A station with a docking port, two cabins and solar panels. Five kerbals fit in. It cannot land.";
        public string StorkAbout { get; set; } = "Two pods with a heat shield on three stages and four boosters. It flies around the Mun and home.";
        public string CraneAbout { get; set; } = "A pod for three with a lander, legs and a ladder. It lands on the Mun, starts again and flies home.";

        public string Of(MissionId mission) => Get(mission);
        public string WhatFor(MissionId mission) => Get(mission + "What");
        public string WhoDoes(MissionId mission) => Get(mission + "Who");
        public string Of(MissionStep step) => step.NextShip == null ? Get(step.Deed) : string.Format(Science, step.NextShip);
        public string About(string ship) => Get(ship + "About");

        /// <summary>
        /// What to do for a step. The way home and the science are others in each mission.
        /// </summary>
        public string How(FirstMission mission, MissionStep step) =>
            step.Deed == Deed.ComeHome ? Get(mission.Id + "Home") : step.Deed == Deed.Science ? Get(mission.Id + "Science") : Get(step.Deed + "How");

        private string Get(object name) => (string)GetType().GetProperty(name.ToString()).GetValue(this);
    }
}
