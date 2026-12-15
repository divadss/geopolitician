# Mezinárodní organizace ve World 2000

Výchozí členství, data vstupu, omezení účasti a zdroje obsahuje [historický katalog](../../data/catalogs/world-2000-profile.json). Vychází mimo jiné z členských seznamů MMF a IBRD a ze statistické ročenky OPEC 1999. Z původních 17 organizací má aktivní pravidla 14. OECD, APEC a SAARC zůstávají v historických datech. Nová hra je nepoužívá ani při odhadu počátečních vztahů. Uložené vztahy se zpětně nepřepočítávají.

Číselné parametry níže jsou herní odhady. Historické zdroje dokládají členství. Simulace neodvozuje budoucí rozhodnutí z pozdějších historických výsledků. Nová rozhodnutí za uplynulý měsíc zveřejní při uzávěrce. Při změně práv se zachová již vypořádaný měsíc.

| Organizace | Dopad a podmínky |
|---|---|
| MMF | Při třetím měsíci platebních potíží může řádná vláda člena přijmout stabilizační program na 12 měsíců. Úvěrový limit je 2,5 % měsíčního výkonu, do dluhu vstupuje jen čerpání. Plán civilních výdajů se krátí o 3 %, podpora vlády jednorázově o bod. |
| Světová banka (IBRD) | Každý věřitel s ročním příjmem alespoň 12 000 USD na osobu financuje nejvýše jeden projekt v členské zemi pod 9 000 USD. Čerpání po 36 měsíců je omezeno menší z hodnot 0,03 % měsíčního výkonu věřitele a 0,6 % výkonu dlužníka a klesá s korupcí a slabou správou. Úrok je 1 % ročně, splátky jistiny trvají dalších 144 měsíců. Platební krize pozastaví čerpání i splácení. Rozvojové úvěry se vedou v zahraničních účtech odděleně od státních dluhopisů. |
| OPEC | Medián návrhů členů určí využití těžební kapacity v rozsahu 72 až 100 %. Skutečná těžba ovlivní nabídku i světovou cenu. Překročení kvóty o více než 0,5 % zhoršuje vztahy s každým dalším členem o 0,15 bodu. |
| ASEAN | Úleva na průmyslovém clu začíná na 20 %, ročně roste o 5 procentních bodů do 80 %. U prvotních produktů je poloviční. Otevřenost vůči investicím mezi dodavateli roste nejvýše o 15 % původní hodnoty. |
| GCC | Stejné zvýhodnění investic jako v ASEAN, volnější pracovní migrace a společné financování infrastruktury nebo krizové pomoci. |
| ESVO | Jednou za pololetí mohou členové jednomyslně schválit jednu společnou dohodu s obchodním partnerem. Úleva na průmyslovém clu činí 50 %, na prvotních produktech 15 %. |
| MERCOSUR | Společný průměr vnějších cel, vnitřní úlevy 90 % a 70 % a volnější pracovní migrace. Při pozastavení práv přestávají výhody platit. |
| OAS a MERCOSUR | Při přerušení činnosti parlamentu, rozpadu státní správy nebo dlouhé ústavní krizi rozhodnou dvě třetiny ostatních způsobilých členů o pozastavení práv. Souhlas zhoršuje vztah hlasující země s dotčenou vládou. Po skončení krize se práva obnovují. |
| OBSE | Pozorování voleb, zprostředkování při vyhrocených sporech. Pověst se zlepší o čtvrt bodu za pozorované volby, klesne o bod za odmítnutí a o tři za zneplatnění výsledku. |
| OAJ | Regionální jednání a společná pomoc. Od roku 2002 může lednové hlasování dvoutřetinovou většinou schválit přechod na Africkou unii. Strop společné pomoci se poté zdvojnásobí. |
| OSN | Hlasování mění vztahy s předkladatelem. Po půl roce mezinárodního konfliktu může samostatné hlasování Rady bezpečnosti schválit pozorovatelskou misi při příměří nebo pozastavit nové přímé investice členů u iniciátora konfliktu. Je třeba devět hlasů a žádné veto. Mise obnovuje jednání a zlepšuje vzájemné postoje. |
| EU | Roční sbližování smluvního práva při podpoře alespoň 40 bodů. Porušování pravidel snižuje soulad. Pod 75 body se kapacita čerpání krátí na polovinu, pod 50 se zastaví. Členské příspěvky pokračují. |
| NATO | Konzultace při krizi a samostatné rozhodnutí spojenců o formě pomoci. Odmítnutí poškozuje vztah se spojencem o tři body vedle dosavadních politických nákladů a ztráty důvěryhodnosti aliance. |
| WTO | Horní mez jednostranné úpravy základního cla činí 1,5 procentního bodu. Po uplynutí lhůty k nápravě klesá průmyslové clo vůči žalobci o bod. Po potvrzeném nesplnění rozhodnutí může žalobce uplatnit dodatečné dva body. Uzavření věci úpravu ukončí. |

Příspěvky na společnou pomoc se rozdělují podle měsíčního výkonu dárců. Strop činí 0,03 % u GCC, 0,01 % u OAJ a 0,001 % u OSN. Každá organizace vybírá za měsíc jednoho příjemce a převádí nejvýše 0,5 % jeho měsíčního výkonu. Každá připsaná částka má protistranu. Pomoc se promítá do opravy škod, zdravotní péče nebo místní infrastruktury.

[Integrační testy](../../tests/WorldSim.Tests/OrganizationTests.cs) pokrývají uzávěrku, pozastavení a obnovu práv, cla, volby a hlasování. [Kontrola mezinárodních účtů](../../tests/WorldSim.Tests/WorldProgressTests.cs) porovnává úvěry a granty obou stran po třináct měsíců.
