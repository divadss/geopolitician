# Živelné pohromy ve World 2000

## Jak spustit kontrolu

V kořeni repozitáře spusť v prostředí .NET 11 následující příkazy.

```sh
dotnet build src/WorldSim.Cli -c Release
dotnet src/WorldSim.Cli/bin/Release/net11.0/WorldSim.Cli.dll disaster-audit data/scenarios/00-world.json 193
dotnet src/WorldSim.Cli/bin/Release/net11.0/WorldSim.Cli.dll disaster-audit data/scenarios/00-world.json 827
```

Za semeno lze přidat název případu nebo `all` a počet měsíců. Příkaz načte celý svět, každou zkoušku začne ze stejného výchozího stavu a po jednotlivých dnech volá `WorldEngine.Advance`. Obchod, ekonomika, politika, konflikty i další náhodné události zůstávají zapnuté. Dva běhy se stejným semenem a stejným vstupem mají stejný výsledek.

Konkrétní země a roky v názvech slouží pouze k identifikaci zátěžových testů. Událost vkládá příkaz `disaster-audit` na druhý den světa. Příkaz volí typ, místo, sílu a případné mořské epicentrum. Následky vypočítá stejný kód jako ve hře. Používáme obyvatelstvo, infrastrukturu, instituce a ceny ze začátku scénáře. Srovnání s historií proto vypovídá hlavně o mechanismu, řádu dopadu a rozdílech mezi regiony. Dvě semena nestačí k měření četnosti stoletých pohrom.

| Případ | První region | Zadaný jev | Síla | Měsíce | Co ověřujeme |
|---|---|---|---:|---:|---|
| vltava-2002 | CZ-31 | povodeň | 0,96 | 3 | Vltava přes Prahu, přechod na Labe a do Saska |
| sumatra-2004 | ID-AC | podmořský otřes | 1 | 3 | přeshraniční tsunami a další otřes |
| katrina-2005 | US-LA | cyklóna | 0,97 | 3 | přílivová vlna a evakuace |
| haiti-2010 | HT-OU | zemětřesení | 0,98 | 6 | zranitelnost, zdravotnictví a pomalá obnova |
| maule-2010 | CL-ML | podmořský otřes | 0,92 | 3 | útlum otřesu a vlny |
| tohoku-2011 | JP-04 | podmořský otřes | 1 | 3 | ztráty kapitálu v průmyslové zemi |
| horn-2011 | SO-GE | sucho | 0,96 | 6 | zásobování vodou, úroda a výživa |
| haiyan-2013 | PHL-2583 | cyklóna | 1 | 3 | dráha přes více ostrovů |
| australia-2019 | AUS-2654 | požár | 0,91 | 3 | přenos kouře mimo místo požáru |
| indus-2022 | PK-KP | povodeň | 1 | 3 | postup po Indu až do Sindhu |
| anatolia-2023 | TR-46 | zemětřesení | 0,95 | 3 | útlum přes hranice do oblasti Aleppa |
| oder-2024 | CZ-80 | povodeň | 0,83 | 3 | česko-polský úsek Odry |

## Jak číst výsledky

[Výsledky všech běhů](disasters.csv) zachycují v prvních sloupcích země, regiony, přímá úmrtí, zranění, evakuace, ztrátu bydlení a škody v milionech USD pro jeden řetězec událostí. Počet evakuací a nasazení záchranářů sčítá zásahy, takže se osoba může vyskytovat opakovaně. Počty zemí a regionů jsou unikátní.

`firstDamage` a `finalDamage` vyjadřují podíl neopravených škod ve výchozím regionu po první a poslední měsíční uzávěrce. Zahrnují i místní okolnosti, které nemají původ v testovaném jevu. `foodLost` je maximum zničených zásob za měsíc v herních jednotkách jídla. `peakCare` ukazuje největší omezení dostupnosti péče v prvním regionu. `peakWaterLoss` zachycuje nejvyšší výpadek zásobování vodou mezi všemi zásahy případu. `maxNutritionStage` sleduje nejhorší stupeň potravinové krize v prvním regionu. U sucha může být přímá úmrtnost nulová. Úmrtí na následky nedostatku jídla a nemocí eviduje samostatná bilance výživy. Bez kontrolního běhu je nelze všechna připsat suchu.

## Výsledek kalibrace

Všech 24 běhů se semeny 193 a 827 dokončilo dohromady 84 měsíců. V každém případě se mezi první a poslední uzávěrkou snížil podíl dosud neopravených škod v původním regionu. Kód při každé měsíční uzávěrce kontroloval konečnost reálné produkce, nezáporné zásoby jídla a rozsah regionálních škod. Dále kontroloval přítomnost očekávaných následných jevů nebo zásahů konkrétních navazujících regionů.

| Kontrola | První série | Po úpravě |
|---|---:|---:|
| Sumatra, počet zasažených regionů | 141 | 84 |
| Maule, přímá úmrtí | 8 883–9 540 | 1 410–1 431 |
| Haiti, přímá úmrtí | 46 959–52 645 | 115 337–126 746 |
| Turecko a Sýrie, zasažené regiony | 14 | 29 |
| Pákistán, přímá úmrtí | 2 422–2 423 | 1 803–1 828 |
| Austrálie, zasažené regiony | 1 | 3 |
| Katrina, zasažené regiony | 1 | 3 |

První série ukázala, že kruhové šíření vln přes pevninu zasahovalo vzdálená pobřeží. Zavedli jsme útlum podle námořní trasy a oddělili sílu otřesu na souši od velikosti vlny. Zvětšili jsme dosah silných vnitrozemských otřesů a upravili vliv stavební odolnosti na úmrtnost. U požárů se vzdálenost šíření kouře přizpůsobuje velikosti regionu. U řek jsme oddělili regulované toky od plavebních komor a vyžadujeme doložený přechod mezi řekami.

Při prvních zkouškách Katriny se cyklóna stáčela k rovníku a její šířka se porovnávala výhradně se středy regionů. Po opravě znaménka a zahrnutí rozlohy území vítr v obou scénářích zasáhl i Mississippi. Test vylučuje bouřkový příliv ve vnitrozemském Arkansasu.

**Otevřené meze kalibrace.** U afrického sucha bylo zasaženo 19 regionů ve třech státech, největší výpadek vody dosáhl 46–49 %. Výchozí region během šesti měsíců nezaznamenal stupeň potravinové krize (nula ve sloupci `maxNutritionStage` označuje chybějící aktivní záznam). Samotné sucho v těchto podmínkách nevyvolalo historický hladomor. Žádné počty ztrát, počáteční konflikty ani omezení přístupu k pomoci se do řešení nevkládají.

## Roční kontrola bez vložené katastrofy

Příkaz `audit data/scenarios/00-world.json 366 193` a druhý běh se semenem 827 prověřily období od 1. ledna 2000 do 1. ledna 2001. V obou případech bylo součástí výpočtu 198 zemí a 3 470 regionů. Oba běhy prošly s nulovým počtem porušení kontrolovaných bilancí. Kontrola zahrnuje i kapitál zničený pohromou odděleně od válečných ztrát a jídlo zničené v den uzávěrky.

## Mechaniky a meze

- **1–10. Výskyt.** Stejná pravidla platí pro všechny správce regionu. Geografický profil vychází z terénu, pokryvu, pobřeží a říční sítě. Měsíční los volí druh podle sezóny, zeměpisné šířky, sucha a oteplování. Samostatný los síly používá pátou mocninu rovnoměrného rozdělení, takže silné případy jsou vzácnější. Do uloženého světa se zapisují dosud nedoručené vlny. Veřejné rozhraní vidí pouze již nastalé dopady. Katalogové události zachovávají původní krátkodobý signál, místní fyzické následky přebírá společná bilance.
- **11–20. Geologie.** Výchozí [seismická expozice](seismicke-ohrozeni-2000.md) a katalog sopek určují riziko. Síla má rozsah 0–1. Otřesy slábnou se vzdáleností, mohou přijít následné otřesy, sesuvy nebo průmyslové havárie. Tsunami vyžaduje silný podmořský otřes v pobřežním regionu. Přenos využívá délku námořní trasy. Popel omezuje letiště a zatěžuje zdravotnictví. Odolnost staveb aproximujeme pomocí příjmu, místních služeb a prevence.
- **21–35. Počasí a řeky.** [Vodní cesty](../../data/catalogs/waterways-2000.csv) doplňuje [síť horních úseků](../../data/catalogs/flood-reaches-2000.csv). V doplňku znamená stříška přítomnost významné nádrže a přípona za dvojtečkou pokračování po uvedené řece. Napojení i poloha nádrží jsou geografická zjednodušení. Nezvyšují objem přepravitelného nákladu. Postup trvá dva dny na úsek, vlna může při poruše hráze zesílit. Déšť, tání a přívalové povodně mají rozdílné podmínky nebo útlum. Dráhy cyklón, popela a kouře používají směr a vzdálenost mezi regiony. Vedro, mráz, sníh, krupobití, tornáda, sucho a lesní požár mají různé profily škod.
- **36–50. Následky.** Přímá úmrtí se jednou promítnou do demografické uzávěrky. Zranění zatěžují péči. Evakuace je dočasná, pohyb obyvatel mezi regiony a za hranice řídí pravidla migrace. Ztráty vody a kouř zvyšují zdravotní zátěž. Výpadky sítí, silnic, železnice, přístavů a letišť se přenášejí přes stávající trhy. Zničené zásoby odečítáme při zásahu. Ztrátu kapitálu zaznamenáváme zvlášť od války. HDP reaguje přes výrobu. Opravy procházejí stávajícím investičním účtem.
- **51–60. Reakce.** Připravenost, včasné varování, kapacita péče a zásah záchranářů omezují následky. Pojistná rezerva je krytá úsporami domácností a částí hotovosti podniků. Stát může čerpat rezervy prostřednictvím běžných transferů. Mezinárodní pomoc používá již existující placené dohody. Pro záchranné práce je dostupná nejvýše dvanáctina aktivních sil bez bojového vytížení v měsíci, po nasazení zůstávají započtené sedm dnů. Jde o souhrnnou kapacitu bez pohybu jednotlivých armád. Reakce místních služeb ovlivňuje ztrátu vládní podpory. Dostupná práce, energie, dodávky a financování omezují obnovu.
- **61–70. Hráč.** Mapa ukazuje samostatné indexy ohrožení a aktuálních dopadů od 0 do 100. V panelu rozvoje je historie pěti let, oběti, škody a postup oprav. Ve vnitřních věcech lze volit prevenci a trvalý pokyn k zásahu. Vážná pohroma je přípustným důvodem pro ústavní nouzový stav. Nabídky a žádosti o pomoc vyřizuje diplomacie. Bez pokynu funguje automatická reakce, pokyny končí spolu s mandátem vlády.

Síly, četnosti, zranitelnost, dostupné záchranné kapacity i parametry šíření jsou modelové. Síť nezahrnuje všechny přítoky a jednotlivé hráze, pobřežní trasa nezohledňuje hloubku moře a regionální souhrny nerozlišují jednotlivé budovy. Při překryvu se dočasná omezení skládají s horní mezí a odeznívají podle nejdelšího zbývajícího dopadu v regionu.
