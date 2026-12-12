"""Model and interior paths of the stock parts with doors (relative to the assets folder), for the preview tools."""
PARTS = {
    "mk1pod_v2": ("Parts/Command/mk1pod_v2/Mk1Pod_v2.mu", "Spaces/mk1pod_IVA/mk1pod_IVA.mu"),
    "mk1-3pod": ("Parts/Command/Mk1-3Pod/Mk1-3.mu", "Spaces/Mk1-3/model.mu"),
    "cupola": ("Parts/Command/cupola/model.mu", "Spaces/cupolaInternal/model.mu"),
    "crewCabin": ("Parts/Command/hitchhikerStorageContainer/model.mu", "Spaces/crewCabinInternals/model.mu"),
    "landerCabinSmall": ("Parts/Command/mk1LanderCan/model.mu", "Spaces/landerCabinSmallInternal/model.mu"),
    "mk2LanderCabin_v2": ("Parts/Command/mk2LanderCan_v2/mk2LanderCan.mu", "Spaces/mk2LanderCanInternal/mk2LanderCanInternal.mu"),
    "mk2LanderCabin": ("Parts/Command/mk2LanderCan/model.mu", "Spaces/landerCabinInternals/model.mu"),
    "Mark1Cockpit": ("Parts/Command/mk1Cockpits/CockpitStandard.mu", "Spaces/mk1CockpitInternal/Mk1StandardIVA.mu"),
    "mk2Cockpit_Inline": ("Parts/Command/mk2CockpitInline/model.mu", "Spaces/mk2InlineInternal/mk2InlineIVA.mu"),
    "mk2Cockpit_Standard": ("Parts/Command/mk2CockpitStandard/model.mu", "Spaces/mk2CockpitStandardInternal/model.mu"),
    "mk3Cockpit_Shuttle": ("Parts/Command/mk3CockpitShuttle/model.mu", "Spaces/MK3CockpitInternal/MK3_Cockpit_Int.mu"),
    "mk3CrewCabin": ("Parts/FuelTank/mk3Fuselage/CREW.mu", "Spaces/MK3_CrewCab_Int/MK3_CrewCab_Int.mu"),
    "Large_Crewed_Lab": ("Parts/Science/LargeCrewedLab/large_crewed_lab.mu", "Spaces/LargeCrewedLabInternals/Large_Crewed_lab_Int.mu"),
    "mk2CrewCabin": ("Parts/Utility/mk2CrewCabin/model.mu", "Spaces/Mk2CrewCabinInternal/MK2_CrewCab_Int.mu"),
}
