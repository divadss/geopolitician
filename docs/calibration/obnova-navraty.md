# Civilní obnova a návraty vysídlených obyvatel

## Co dokládají dobové prameny

- V Sieře Leone pomohl program od dubna 2001 do začátku prosince 2002 přesídlit asi 220 tisíc vnitřně vysídlených lidí. Zpráva zaznamenává také postupný růst školní docházky a očkování. [OSN, S/2002/1417, odst. 30 a 32](https://digitallibrary.un.org/record/482729/files/S_2002_1417-EN.pdf) a [místní rešerše](../../data/research/inbox/m4-humanitarian/sle-final-resettlement-and-services-2002-2003/packet.json).
- Do června 2003 se do Sierry Leone od roku 2001 vrátilo odhadem 234 tisíc uprchlíků, z toho 141 tisíc s pomocí UNHCR. Opravy škol, zdravotnických zařízení a silnic pokračovaly. [OSN, S/2003/663, odst. 58–59](https://digitallibrary.un.org/record/498111/files/S_2003_663-EN.pdf) a [místní rešerše](../../data/research/inbox/m4-humanitarian/sle-displacement-repatriation-and-recovery-2000-2003/packet.json).
- V Eritreji se do září 2001 vrátilo přibližně 170 tisíc vnitřně vysídlených lidí a 70 tisíc dál žilo v dočasných táborech. Zpráva samostatně uvádí 20 984 repatriovaných uprchlíků ze Súdánu. [OSN, S/2001/843, odst. 23–24 a 28](https://digitallibrary.un.org/record/447940/files/S_2001_843-EN.pdf) a [místní rešerše](../../data/research/inbox/m4-humanitarian/eth-eri-civilian-displacement-and-recovery-2000-2003/packet.json).

Prameny ukazují, že návraty trvaly měsíce až roky a probíhaly souběžně s obnovou služeb. Měsíční sazby a prahy níže jsou herní odhady. Historické součty se do populace nepřičítají.

## Jak funguje obnova ve World 2000

Každá měsíční uzávěrka nejprve odečte od dodaných investic náhradu odpisů. Při nových škodách mohou opravy využít nejvýše 0,02 % regionálního kapitálu včetně dosud neopravené části. Po skončení škod roste strop z 0,04 % na 0,14 % měsíčně během jednoho roku. Omezení dopravy a dodávek energie jej mohou snížit až na polovinu. Skutečné opravy vždy omezuje objem zbývajících škod i investic.

Z oprav připadá 60 % přednostně na elektřinu, potom dopravu a veřejné služby. Zbytek se rozděluje podle neopravené části jednotlivých odvětví včetně průmyslu. Náklady odpovídají podílu oprav ve skutečně zakoupeném zboží a službách. Grant kryje část těchto nákladů. HDP, investice i počet obyvatel se zaúčtují jen jednou.

## Návraty podle regionu původu

Návraty se pozastaví při indexu dopadů nad 0,01 nebo pokud je pokrytí potřeby jídla pod 50 % či energie pod 25 %. Jinak rozhoduje dostupnost energie (30 %), zdravotní péče (25 %), jídla (25 %) a zaměstnání (20 %). Výsledek snižuje poškození dopravy a služeb. Model používá právě uzavřenou expozici a poslední zveřejněné údaje o službách.

- Uprchlíci se vracejí prostřednictvím jedné zpětné migrační trasy. Měsíční poptávka roste v prvních šesti klidných měsících z 1,83 % na 6 % zbývajících osob před zohledněním místních podmínek. Zlomky osob se přenášejí. Stěhování podléhá společným kapacitám odjezdů, ubytování a vstupu do země.
- U osob dočasně ubytovaných prostřednictvím civilní ochrany se mění pouze zůstatek vysídlení. Měsíční limit roste během 180 klidných dnů ze 3 % na 16 % zbývající skupiny. Omezují ho volná místa po migraci, místní podmínky, denní kapacita a minimální počet klidných dnů. Obnovení nebezpečí návraty zastaví do další uzávěrky.

Při plně funkčních službách, bez dalších omezení a pro 10 000 uprchlíků se podle vzorce vrátí za rok 4 575 lidí. Při dostupnosti služeb 60 % se za stejnou dobu vrátí 3 043 lidí. Jde o kontrolní výpočet citlivosti, nikoli o předpověď pro konkrétní zemi.

## Kontrola výsledků

Země vykazuje počty vysídlených na konci měsíce, skutečné návraty za měsíc, počet dosud opravovaných nebo právě opravených regionů a zaplacené opravy v milionech USD v kurzu uzávěrky. Podíl obnovy porovnává součet všech dokončených oprav se všemi zaznamenanými škodami při stálých cenách a výchozích kurzech. Regiony se započítávají podle aktuálního správce v účetnictví. Po ukončení obnovy a návratů hlášení zaniká.

[Testy](../../tests/WorldSim.Tests/CivilianReconstructionTests.cs) kontrolují součet odvětvových zůstatků, společnou kapacitu bydlení, zastavení návratů při zhoršení situace, načtení starší skupiny uprchlíků a shodu hlášení s měsíční uzávěrkou světa.
