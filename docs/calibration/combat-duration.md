# Délka bojů a vojenské ztráty ve World 2000

Další měření a rozklad změn po úpravě posil jsou v [navazujícím srovnání](reinforcements.md).

## Postup

Srovnání vychází z verze s [autonomním plánováním](army-planning.md). Jako pevný základ slouží [předchozí výstup](army-planning.csv) a čtyři další běhy se stejnou verzí. Všech pět společných vyhlášení války má stejný počáteční stav 1. ledna 2000 a horizont 1 096 dní. Rusko zahajuje válku proti USA, Čína se zapojuje ještě před prvním krokem. Další účastníky, pohyby, příměří a mír určuje hra. Po míru lze ještě sedm dní zemřít na následky zranění. Tato doba se nezapočítává do trvání války.

```sh
dotnet build src/WorldSim.Cli -c Release
python3 scripts/ground-calibration.py --quick --jobs 3 --out .local/duration
python3 scripts/ground-calibration.py --joint-seeds 2000 42 17 81 22 --jobs 3 --out .local/joint
```

- `combatDays` počítá dny s vyhodnocenou regionální akcí nebo se zapojením sil v zámořské kampani podle válečné kroniky. Jednotlivé letecké či raketové útoky se evidují zvlášť. Dny na moři, ve vzduchu a na souši se mohou překrývat.
- `landDays` zahrnuje i postup bez odporu. `opposedDays` vyžaduje alespoň jeden úsek s kladnou délkou kontaktu. Souběžné úseky se v kalendáři počítají jen jednou. `episodes` a `longestContact` měří počet a nejdelší délku souvislých období s pozemními boji napříč frontami. `interruptions` sečte dny bez pozemního střetu do uzavření míru, včetně čekání na první kontakt. Při více pozastavených frontách uvádí důvod první bez příměří.
- `ServiceDeaths` zahrnuje všechny vojenské příčiny úmrtí a všechny účastníky včetně těch, kteří později odešli. `groundDeaths` je součet hlášení pozemních front. `militaryWounded` zahrnuje jen vojáky, zatímco `Injured` zahrnuje i civilní zranění. Úmrtí na následky zranění se z počtu zraněných zpětně odečítají.

## Změny modelu

1. Výpadek kontaktu na již aktivní mezistátní frontě zachová původní mandát, pokud obě vlády stále smí pokračovat. Případná ztráta státní moci nebo politické pozastavení mají přednost. Po týdnu bez kontaktu plánovač zahodí zastaralé informace o stavu sil při rozhodování o novém nasazení. Stále musí existovat cesta, rozpočet, dostupné jednotky a přepravní kapacita.
2. Pokud útočník dosud usiluje o konkrétní region, dobré zásobování, podpora a nízké vyčerpání snižují pravděpodobnost místního příměří až o 85 %. Ujednané příměří a přijaté podmínky míru zůstávají v platnosti.
3. Pro výpočet vyřazených vojáků na každé frontě se sledují nepřerušené dny skutečného kontaktu. Při 1 000 až 10 000 zapojených na slabší straně roste základní koeficient z 0,003 na 0,0048. Horní mez dále roste rovnoměrně na 0,0078 mezi prvním a 22. dnem. Přerušení kontaktu vrátí koeficient na výchozí hodnotu. Mikrostáty v omezeném bojišti a malé potyčky nedostaly žádné zvýšení. Zdravotní péče a evakuace dál ovlivňují podíl smrtelných případů.
4. U současně potopených a poškozených lodí se podíl smrtelných případů váží podle počtu zasažených členů posádek každé skupiny. Dřív se vyšší riziko potopené lodi vztahovalo také na všechny poškozené lodě z téhož hlášení.

Koeficienty jsou pracovní předpoklady hry. [Historické zdroje a jejich definice](ground-losses.md) poskytují souhrnné počty obětí. Nedokládají denní pravděpodobnosti ani počty skutečně nasazených osob v jednotlivých úsecích.

## Společné vyhlášení války Ruska a Číny proti USA

V hlavním běhu s počáteční hodnotou generátoru 2000 přišel první kontakt 6. ledna 2000. Pozemní boje v polském Pomořském vojvodství začaly 20. dubna. Po kalibraci udrželo Polsko kontrolu 23. listopadu 2000. V této variantě nedošlo k vylodění na americkém území. Čína odešla z války 1. ledna 2002. Hlavní strany přijaly dohodu bez reparací 1. února a uzavřely mír 23. února 2002.

| Ukazatel pro celou válku | Před | Po |
| --- | ---: | ---: |
| Dní od vyhlášení do míru | 784 | 784 |
| Dní s akcí podle kroniky | 346 | 392 |
| Dní s pozemními střety | 128 | 218 |
| Pozemní osobodny | 3 022 816 | 5 990 501 |
| Nejvíce vojáků v přímém pozemním boji za den | 36 659 | 36 927 |
| Padlí na souši | 1 866 | 5 524 |
| Padlí na souši na 1 000 osobodnů | 0,617 | 0,922 |
| Vojenská úmrtí celkem | 37 707 | 37 267 |
| Z toho příslušníci námořnictva | 26 422 | 22 524 |
| Vojenští ranění | 39 379 | 54 163 |
| Civilní úmrtí | 844 | 916 |
| Vysídlení | 14 957 | 17 911 |

V předchozí verzi hra vykázala po posledním pozemním kontaktu 370 dní čekání na mandáty. Po úpravě se obránci podařilo ukončit střet přímo na frontě. Válečná rada dál jednala o celé válce. Vyšší pozemní ztráty souvisí jak s delší účastí, tak s růstem rizika při trvajícím kontaktu. V námořnictvu se současně snížila smrtnost při smíšeném poškození lodí a změnil se průběh kampaně. Rozdíl v součtu nelze připsat jedinému koeficientu.

| Účastník | Vojenská úmrtí po úpravě |
| --- | ---: |
| Rusko | 15 260 |
| Čína | 13 836 |
| USA | 5 101 |
| Ostatní spojenci USA | 3 070 |
| Celkem | 37 267 |

## Citlivost na počáteční hodnotu generátoru

[Pět párových běhů](combat-pairs.csv) ukazuje, že hlavní scénář měl největší nárůst délky pozemních bojů. Čtyři starší kontrolní výstupy postrádají podrobnosti o jednotlivých obdobích kontaktu. V CSV jsou tyto hodnoty prázdné. Pro porovnání proto používáme `landDays` v obou verzích. V žádné z deseti variant nebyl zaznamenán postup bez odporu.

| Medián přes pět běhů | Před | Po |
| --- | ---: | ---: |
| Dny s akcí podle kroniky | 362 | 364 |
| Dny na pozemní frontě | 220 | 218 |
| Padlí na souši | 2 925 | 3 754 |
| Všechna vojenská úmrtí | 36 440 | 34 861 |
| Z toho příslušníci námořnictva | 24 328 | 21 359 |
| Vojenští ranění | 39 740 | 45 975 |

Pozemní boje se prodloužily ve čtyřech dvojicích, ve variantě 22 se zkrátily o 79 dní. Datum míru se v žádné dvojici nezměnilo. Ve variantách 17 a 42 došlo k vylodění na Severních Marianách. Pět dvojic stačí k ověření rozdílných průběhů, ale neposkytuje spolehlivý odhad četnosti vylodění.

## Kontrolní případy a zbývající odchylky

[Porovnání s devíti historickými případy](combat-reference-results.csv) používá pro COW vojenská úmrtí, pro UCDP součet vojenských a přímých civilních úmrtí. Hra má vlastní výchozí podmínky roku 2000, vojenské cíle, politické změny a logistiku.

- V 71denním srovnání Indie a Pákistánu vzrostl počet vojenských úmrtí ze 743 na 1 105 při historické referenci 1 172. Tento případ sloužil k ladění a není nezávislým ověřením.
- Válka Itálie s Vatikánem zůstala u pěti dní pozemních bojů a nulových vojenských úmrtí.
- U Iráku a Íránu se zvýšila délka pozemního nasazení z 68 na 193 dní v sedmi obdobích. Mír ale přišel už 25. listopadu 2000. U Ruska a Ukrajiny vzrostl počet dní na frontě ze 186 na 203, z toho 197 se skutečným střetem. Dalších 385 dní bez pozemních střetů spadalo pod příměří. V obou případech zůstává rozsah proti historickým válkám výrazně menší.
- Také ostrovní střet Argentiny a Británie zůstal malý. Při maximu 913 zapojených na souši a osmi dnech oboustranných bojů se evidovala pouze dvě vojenská úmrtí v celé válce. Další ladění vyžaduje samostatné ověření rozsahu nasazení a schopnosti udržet zásobování vzdáleného bojiště.
