misfits-ghoul-feral-warning = Your muscles spasm briefly.
misfits-ghoul-feral-danger1 = Your muscles jerk violently.
misfits-ghoul-feral-danger2 = You snarl involuntarily.
misfits-ghoul-feral-danger3 = You have an overwhelming sense of dread.
misfits-ghoul-feral-critical = You move as through a dream. Everything is hazy. Everything will be alright soon.
misfits-ghoul-feral-complete = Your mind has succumbed to bestial instinct!
misfits-ghoul-feral-examine = { CAPITALIZE(SUBJECT($target)) } {CONJUGATE-BE($target)} twitching involuntarily.
misfits-ghoul-feral-danger1-others = jerks suddenly.
misfits-ghoul-feral-danger2-others = jerks and snarls!
misfits-ghoul-feral-critical-others = violently convulses and roars!
reagent-effect-guidebook-modify-feralization = Changes feralization by { $delta } per cycle, down to a minimum of { $threshold }.
drug-ambience-bitterdrink-1 = The bitterness crawls across your tongue and settles deep.
drug-ambience-bitterdrink-2 = Your stomach twists, then steadies under the foul brew.
drug-ambience-cleansing-powder-1 = A heavy, rolling wave of drowsiness begins to gnaw the rads away.
drug-ambience-cleansing-powder-2 = Warmth seeps into your veins as the powder begins to scour the sickness clean.
drug-ambience-radaway-1 = A metallic warmth rolls through you as the sickness starts to recede.
drug-ambience-radaway-2 = A taste like rust lingers while the ache in your bones loosens.
drug-ambience-radaway-diluted-1 = A thin medicinal warmth takes the edge off the radiation sickness.
drug-ambience-radaway-diluted-2 = The relief comes slow and watery, but it comes.
drug-ambience-radx-1 = A dry chemical coat settles over your mouth and throat.
drug-ambience-radx-2 = Your skin prickles like something is bracing you from the inside.
reagent-desc-bitterdrink = A mixture of crushed plants and brahmin milk boiled over a fire. Purges poison and radiation from body.
reagent-desc-cleansing-powder = a tribal remedy for radiation exposure developed by wasteland herbalists. Works slowly, inefficiently, and makes you drowsy, but it's better than the alternative.
reagent-desc-diluted-radaway = A diluted odd reagent that cures your radiation at a slower rate.
reagent-desc-pilgrims-remedy = A mild wasteland cure-all made from common medicinal plants, useful for wounds, toxins and light radiation exposure.
reagent-desc-prussian-blue = An insoluble binding agent used to slowly draw certain radioactive contaminants and toxins out of the body.
reagent-desc-rad-x = A reagent that makes you resistant to radiation.
reagent-desc-radaway = An odd reagent that cures your radiation.
reagent-desc-x111-compound = An advanced radiological treatment that strips large amounts of radiation from the body at alarming speed.
reagent-name-bitterdrink = bitterdrink
reagent-name-cleansing-powder = cleansing powder
reagent-name-diluted-radaway = diluted radaway
reagent-name-pilgrims-remedy = pilgrim's remedy
reagent-name-prussian-blue = prussian blue
reagent-name-rad-x = rad-x
reagent-name-radaway = radaway
reagent-name-x111-compound = x-111 compound
reagent-physical-desc-gleaming = gleaming
reagent-physical-desc-scouring = scouring
trait-description-MisfitsFeralRage =
    You can feel it in your bones, your ticket is coming up; you're turning feral.
    You can stave off the changes with RadAway, but you can't stop what's coming forever.
trait-name-MisfitsFeralRage = Feral Rage
species-name-ghoul = Ghoul
species-name-ghoul-glowing = Glowing Ghoul

ghoul-reversal-reagent-self = The Promethine floods your cells — the radiation markers begin to dissolve! You can feel yourself returning to normal...
ghoul-reversal-reagent-others = shudders as the Promethine takes hold — their ghoulish appearance slowly receding
ghoul-reversal-reagent-too-old = The Promethine has no effect. The ghoulification markers are too deeply set to be reversed by chemistry.

ghoulify-on-death-self = The fatal dose of radiation tears through your body — but instead of killing you, it transforms you. You are a ghoul now.
ghoulify-on-death-others = collapses from radiation... then rises again, skin twisted and eyes hollow — now a ghoul


reagent-effect-guidebook-ghoul-reversal = reverse ghoulification if administered within 12 hours of exposure ({ $chance ->
  [1] always
  *[other] { $chance } chance
})

reagent-name-promethine = Promethine
reagent-desc-promethine = An extraordinarily rare compound synthesized from RadAway, RadX, and cellular catalysts. Clinical studies suggest it can suppress and reverse the FEV radiation cascade responsible for ghoulification — but only within a narrow window after initial exposure. After 12 hours, the cellular mutation becomes permanent.
reagent-physical-desc-luminous = luminous golden

damage-type-starvation = Starvation
damage-type-dehydration = Dehydration
damage-group-malnutrition = Malnutrition

ghoul-reversal-self = You feel warmth spreading through your veins as your skin returns to normal.
ghoul-reversal-others = shudders as their ghoulish features fade and their skin returns to normal
ghoul-reversal-not-ghoul = This compound only reverses ghoulification.
