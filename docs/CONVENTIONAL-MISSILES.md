# Konvenční střely ve World 2000

V přehledu **Bezpečnost → Konvenční střely** je vedle sebe dostupná zásoba, výroba a spotřeba. Rozbalením řádku lze zjistit, co je na cestě, kde vázne objednávka nebo kolik kusů už překročilo životnost. Sklad je okamžitý stav. Výroba, obchod, použití a vyřazení jsou součty od otevření evidence.

## Jak číst jednotlivé sklady

| Kategorie | Co čerpá zásobu | Obměna série |
| --- | --- | ---: |
| Protiletadlové | Pozemní a lodní protivzdušná obrana | 18 let |
| Vzduch–vzduch | Stíhací obrana a střet doprovodu se stíhači | 18 let |
| Vzduch–země | Řízená výzbroj leteckých misí včetně ozbrojených dronů | 16 let |
| Protilodní | Útoky proti plavidlům | 20 let |
| S plochou dráhou letu | Námořní údery na pozemní cíle | 20 let |
| Konvenční balistické | Podpora na aktivní frontě | 24 let |
| Protitankové řízené | Pozemní střety s obrněným protivníkem | 14 let |

Kategorie se vzájemně vylučují. Námořní protilodní střela se odečte pouze z protilodní zásoby. Letecká výzbroj proti pozemním cílům patří do vzduch–země i při dlouhém doletu. Jaderné zásoby mají [samostatný účet](ARMAMENTS.md#strategický-program).

Výchozí zásoba obsahuje různě staré kusy, takže se obměňuje postupně. Další dodávky se sdružují podle roku výroby s váženou technologickou úrovní. Boj přednostně spotřebuje nejstarší kusy. Při nedostatku se omezí počet pokusů o zachycení, podpora proti obrněncům nebo podíl řízené výzbroje. Počítadlo nevyřízených požadavků zahrnuje jen skutečně vyžádané kusy. Mise zamítnutá před výdejem ho nezvyšuje.

Stát může objednávat už za míru. Pokud zásoba některé kategorie klesne pod 55 % potřeby, dostane při měsíční uzávěrce přednost největší relativní nedostatek. Ostatní se v pořadí střídají. Výběr obchodních partnerů zohledňuje schopnost doplnit chybějící kategorii. Válka zvyšuje požadovanou rezervu a podíl dostupných prostředků pro střely. Závody sdílejí s ostatní výrobou investice, pracovníky a dostupné materiály. Ani naléhavá objednávka neobejde embargo.

Tři obory linek zahrnují letecké a protiletadlové, námořní a pozemní střely. Držitel dovezených balistických střel nebo střel s plochou dráhou letu musí pro samostatnou výrobu disponovat i odpovídajícím průmyslovým programem. Ten může existovat při zahájení hry nebo vzniknout díky modernizaci. Část rozpracované série lze zaplatit před dokončením prvního kusu. Licenční výroba zaměstnává domácí linku a část platby dostane zahraniční partner. Dovezená střela se započítá do skladu až při převzetí, nejdříve při další uzávěrce. Při trvající blokaci se po šesti měsících odepíše. Při rozdělení státu se převedou fyzické zásoby. Staré zakázky a historie výroby zůstávají původnímu státu.

## Výchozí stav a historické srovnání

Odhady pro rok 2000 vycházejí ze [skladby techniky](../data/catalogs/equipment-2000.tsv), velikosti ozbrojených sil, připravenosti a technologické úrovně. U námořních útoků na pevninu a konvenčních balistických střel samotný počet lodí a raketometů vedl k chybným výsledkům. Proto [výchozí registr](../data/catalogs/security-2000.json) uvádí odhad použitelné zásoby pro tyto dvě kategorie. Státy bez záznamu začínají v těchto kategoriích s nulou. To je konzervativní předpoklad při neúplných datech. Novou potřebu mohou vytvořit investice a modernizace i u států vzniklých během hry.

- [Americké ministerstvo obrany](https://history.defense.gov/Portals/70/Documents/annual_reports/2001_DoD_AR.pdf#page=99) uvádí pořízení 1 650 kusů ATACMS Block I do roku 1997. Počet raketometů původně dával jen 187 kusů. Herní výchozí stav pro celou konvenční balistickou kategorii je 1 600. U dalších zemí slouží jako vodítko [přehled programů a stavu v roce 1999](https://irp.fas.org/threat/missile/summary.htm). Velikost skladů a podíl vyhrazený pro konvenční použití jsou odhady.
- [CRS v dubnu 1999](https://www.everycrsreport.com/files/19990420_RS20162_296148180b49a7d80e8a750a64358619bc5a0c1d.html) odhadovala celkovou americkou zásobu Tomahawků na přibližně 2 500 až 2 600 kusů různých variant. Pro námořní údery na pevninu počítá hra s 2 100 dostupnými kusy. [Britský parlament](https://hansard.parliament.uk/commons/2006-02-09/debates/2d5b5ed9-ce5b-47a9-8b48-3186ba2b433e/CruiseMissiles) uvádí nákup 48 a 17 kusů v letech 1997 a 1998. Herní odhad disponibilní britské zásoby je 50.
- Zprávy o amerických programech uvádějí do prosince 2009 dodání [1 930 sériových Tactical Tomahawk](https://www.esd.whs.mil/Portals/54/Documents/FOID/Reading%20Room/Selected_Acquisition_Reports/17-F-0571_FY2009_SARS/TACTOM_SAR_Dec_2009.pdf#page=31), [960 JASSM](https://www.esd.whs.mil/Portals/54/Documents/FOID/Reading%20Room/Selected_Acquisition_Reports/17-F-0571_FY2009_SARS/JASSM_SAR_Dec_2009.pdf#page=34) a [835 PAC-3](https://www.esd.whs.mil/Portals/54/Documents/FOID/Reading%20Room/Selected_Acquisition_Reports/17-F-0571_FY2009_SARS/PAC%203_SAR_Dec_2009.pdf#page=38). [Zpráva AMRAAM za rok 2010](https://www.esd.whs.mil/Portals/54/Documents/FOID/Reading%20Room/Selected_Acquisition_Reports/FY_2010_SARS/AMRAAM-SAR-25_DEC_2010.pdf#page=43) uvádí 9 670 sériových dodávek sledovaného programu.
- [Boeing](https://boeing.mediaroom.com/2004-05-06-Boeing-Delivers-7-000th-Harpoon) ohlásil sedmitisící Harpoon v roce 2004. [Lockheed Martin](https://news.lockheedmartin.com/2014-12-02-40-000-Javelin-Missiles-Delivered-and-Counting) ohlásil 40 tisíc dodaných Javelinů v roce 2014. Jde o součty za dobu trvání konkrétních programů.

Zdroje se liší pokrytím zemí, variant i let. Umožňují porovnat řád velikosti. Přesná světová produkce ani skutečné zásoby všech zemí z nich určit nejdou. Doby obměny, ceny, podíly kapacit a spotřeba jsou herní parametry. Hra nepředepisuje budoucí historické dodávky.

## Opakování měření

Z kořene repozitáře lze spustit celou sadu v Bashi. Příkaz vypisuje na standardní výstup každý měsíc jeden řádek za zemi a kategorii. Průběh posílá na standardní chybový výstup.

```bash
dotnet build src/WorldSim.Cli -c Release
for seed in 2000 2047
do
  for scenario in world land island coalition
  do
    months=24
    if [ "$scenario" = world ]
    then
      months=120
    fi
    dotnet src/WorldSim.Cli/bin/Release/net11.0/WorldSim.Cli.dll missile-audit \
      data/scenarios/00-world.json "$months" "$seed" "$scenario" > "/tmp/$scenario-$seed.csv" || exit 1
  done
done
```

Každý běh začíná 1. ledna 2000 a prochází běžným denním krokem celého světa. Scénář `world` ponechává i vznik konfliktů simulaci. Scénáře `land`, `island` a `coalition` nastaví pouze počáteční konflikt a ve třetím případě i účast Číny na ruské straně. Další spojenci, výsledek, případný mír i poválečné doplnění zásob vycházejí z běžného vývoje.

Pro součty za období se použije pouze poslední měsíc. Sloupec `warDays` se na řádcích opakuje. Kontrola při každé uzávěrce vyžaduje následující rovnosti pro každou kategorii.

- Počáteční stav + čisté územní převody + vyrobeno + dovezeno = zásoba + vyvezeno + použito + vyřazeno.
- Světový vývoz = převzatý dovoz + na cestě + odepsáno při dopravě.
- Součet čistých územních převodů je nula.

Licenční kusy jsou podmnožinou výroby. Kontrolují se i rozpracované zakázky, stropy výrobních linek a rovnost měsíčních plateb za vývoz a dovoz zbrojní techniky.

## Výsledky kalibrace

Všech osm běhů prošlo 384 měsíčními uzávěrkami. Druhá kontrola exportů ověřila 535 724 měsíčních záznamů skladů včetně jedinečnosti kategorie, množství, úrovně, územních převodů a mezinárodní bilance. Žádná linka nepřekročila kapacitu. Na začátku bylo v každém běhu 198 zemí. Na konci obou desetiletých běhů jich bylo 209 a 203.

### Svět od ledna 2000 do konce roku 2009

| Kategorie | Zásoba na začátku | Výroba 2000 | Výroba 2047 | Použito 2000 | Použito 2047 |
| --- | ---: | ---: | ---: | ---: | ---: |
| Protiletadlové | 190 217 | 38 535 | 44 431 | 3 459 | 1 479 |
| Vzduch–vzduch | 64 016 | 25 039 | 25 173 | 3 906 | 2 283 |
| Vzduch–země | 44 289 | 30 149 | 30 431 | 4 803 | 4 957 |
| Protilodní | 5 743 | 3 986 | 3 936 | 50 | 35 |
| S plochou dráhou letu | 2 150 | 3 927 | 3 597 | 0 | 2 |
| Konvenční balistické | 4 639 | 2 630 | 2 617 | 30 | 1 |
| Protitankové řízené | 659 220 | 216 660 | 238 477 | 690 | 139 |
| **Celkem** | **970 274** | **320 926** | **348 662** | **12 938** | **8 896** |

Čísla 2000 a 2047 v záhlaví označují semena. Oba světy používají stejné období. Stará hodnota 391 a 500 kusů zachycovala pouze doplňování zásoby pro lodní údery. Nejbližší kategorií pro srovnání jsou nyní námořní střely s plochou dráhou letu. Jen USA vyrobily 2 219 a 1 856 kusů této kategorie, z toho vyvezly 80 a 20. Pro srovnání má americký program Tactical Tomahawk ve sledované zprávě 1 930 sériových dodávek. Zahrnuje pouze jednu variantu a jiný průběh dodávek. Ve hře se výroba rozbíhá už na začátku období.

| Světový účet | Semeno 2000 | Semeno 2047 |
| --- | ---: | ---: |
| Výroba v licenci | 8 311 | 8 162 |
| Vývoz | 15 771 | 13 347 |
| Převzatý dovoz | 15 641 | 13 242 |
| Na cestě na konci období | 91 | 102 |
| Odepsáno během přepravy | 39 | 3 |
| Vyřazeno kvůli stáří | 636 724 | 638 883 |
| Nevyřízená poptávka při výdeji | 751 | 52 |
| **Konečná zásoba** | **641 408** | **671 052** |

Zásoby klesly o 33,9 % a 30,8 %. Pokles táhne hlavně obměna protitankových střel. Z původních 659 220 kusů bylo v obou světech vyřazeno přibližně 470 tisíc. U střel s plochou dráhou letu naopak světová zásoba vzrostla na 4 993 a 4 664 kusů, přestože jejich bojové využití bylo v běžných světech minimální. Nejistotu představuje zejména věková struktura původních zásob a četnost prodloužení životnosti ve skutečných armádách. Herní model počítá s vyřazením po stanovené době.

### První dva roky ve válečných scénářích

Každý řádek sčítá pouze uvedené země, včetně jejich dalších závazků a měsíců po případném míru. Sloupec „Běžná výroba“ ukazuje stejné země za prvních 24 měsíců ve světě se stejným semenem bez zadané války. Dny označují trvání zadaného konfliktu.

| Účastníci | Semeno | Dny | Běžná výroba | Výroba ve scénáři | Použito | Nevykryto při výdeji |
| --- | ---: | ---: | ---: | ---: | ---: | ---: |
| Indie a Pákistán | 2000 | 315 | 2 319 | 2 202 | 5 933 | 389 |
| Indie a Pákistán | 2047 | 371 | 2 247 | 1 335 | 6 360 | 407 |
| Čína a Tchaj-wan | 2000 | 441 | 3 225 | 4 651 | 8 515 | 0 |
| Čína a Tchaj-wan | 2047 | 378 | 2 965 | 5 028 | 8 471 | 90 |
| Rusko a Čína proti USA | 2000 | 511 | 26 025 | 34 971 | 15 295 | 0 |
| Rusko a Čína proti USA | 2047 | 357 | 28 909 | 42 975 | 11 504 | 0 |

- Indie v prvním zkušebním běhu dovezla pouze 22 a 0 střel vzduch–vzduch. Po úpravě priorit a výběru partnerů včetně dalších změn výchozího stavu dovezla 106 a 71. Na konci měla 49 a 22 kusů. Pákistán dovezl 20 a 13 kusů a skončil se 2 a 0 kusy. Při omezeném dovozu může nedostatek přetrvat i po míru.
- Tchaj-wan v obou případech vyčerpal počátečních 1 660 střel vzduch–vzduch i následný dovoz 17 a 49 kusů. Nulový počet nevyřízených požadavků v prvním běhu proto nelze zaměňovat za dostatečnou rezervu.
- Koaliční válka prověřila i námořní údery. USA použily 239 a 156 střel s plochou dráhou letu. Samotné USA vyrobily 31 897 a 38 539 střel všech druhů. Součet za koalici tak může zakrýt velké rozdíly v možnostech jednotlivých států.

Kalibrace vedla k oddělení držby od vlastní výroby, opravě výchozích zásob, změně priorit nákupu a odstranění zaokrouhlovací odchylky při plném vytížení linek. Dvě semena zachycují citlivost na průběh hry. Neposkytují statistické rozdělení délky válek ani přesné historické světové součty.
