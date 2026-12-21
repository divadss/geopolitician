# Pozemní střety a evidence ztrát ve World 2000

Na tuto první kalibraci navazuje [měření délky bojů a ztrát po zavedení plánovače](combat-duration.md).

## Jak měření zopakovat

Ze základního adresáře projektu spusťte `dotnet build src/WorldSim.Cli -c Release` a poté `python3 scripts/ground-calibration.py --jobs 4`. Výstup v `.local/ground-calibration` obsahuje samostatné záznamy JSON, souhrn a porovnání s historickými počty. Volbu `--resume` lze použít po přerušení se stejnou verzí kódu a dat. Jednotlivý běh umožňuje příkaz

```sh
dotnet src/WorldSim.Cli/bin/Release/net11.0/WorldSim.Cli.dll front-audit data/scenarios/00-world.json 1096 2000 --losses RUS USA
```

Varianta RUS USA zahrnuje společné vyhlášení války s Čínou. Testovací nástroj pouze nastavuje výchozí konflikt. Další průběh včetně všech přesunů řídí hra. Žádné příkazy pro hráče nepřibyly.

## Veličiny a meze

- Každá fronta zůstává jediným územním a účetním celkem. Souběžné střety uvnitř regionu probíhají v úsecích s vlastním počtem vojáků, tlakem, intenzitou, délkou kontaktu a posunem. Součet počtů za úseky se musí přesně rovnat počtu bojujících na příslušné straně. Délka linie se mění podle zakřivení dosavadního rozhraní. Horní mez 1,75násobku původní šířky omezuje vliv hrubého prostorového rozlišení.
- Při hodnocení rozsahu jsou oddělené přidělené síly, zázemí, zálohy na frontě a přímá účast. Střídání vojáků je modelované v rámci přidělených sil. Vyčerpání vlády měří válečná rada, vyčerpání fronty ovlivní přísun čerstvých sil a jednotky mají vlastní únavu.
- Intenzita schválená vládou ovlivňuje tempo. V rozsáhlém konfliktu k ní přistupují kapacity, stav přípravy a zásobování. Přípravu lze zahájit mimo pevné kalendářní cykly. Následuje nejméně dvanáct zásobených přípravných dní. Při slabším toku dodávek musí před útokem vzniknout vyšší zásoba. Přerušená trasa větší kapacitu nevytvoří. Využití fungující trasy se postupně zlepšuje nejvýše o 24 % a nedostupná trasa zůstává nedostupná.
- Přímé ztráty vycházejí z počtu osob v kontaktu, doby bojů, postoje a koncentrace sil. Boj s přítomným protivníkem může způsobit ztráty i při nulovém posunu linie. Ztráty posádek pozemní techniky vycházejí pouze z přírůstku zničených kusů včetně nákupů. Podíl 45 % z obsazení je modelový předpoklad. Opravy ani opuštění techniky samy o sobě ztráty posádek nezakládají.
- Každý měsíční řádek je za obě strany jedné fronty. Bojové hodiny se sčítají přes úseky. Současné střety tak mohou mít více než 24 hodin za kalendářní den. Osobodny vznikají součtem denních počtů přímo zapojených vojáků. Padlí na 1 000 osobodnů měří riziko při nasazení.
- Klasifikace přímých úmrtí na ostřelování, posádky a ostatní je proporcionální rozklad modelované expozice. Úmrtí v nemocnici je samostatná kategorie. Po sedmi dnech se takový případ přesune ze zraněných do padlých v původním měsíci a na původní frontě, i při uzavřeném míru. Přetížení léčby se řídí obsazením péče včetně pacientů z předchozích dní. Nově zajatí a nezvěstní jsou přírůstky. Jejich pozdější propuštění nebo nalezení mění aktuální národní stav.
- Do pozemních přehledů nepatří zásahy základen, ztráty během přepravy, posádky lodí, samostatné letecké operace ani nebojové ztráty. Tyto případy zůstávají v celkovém účtu války.

## Historické srovnání

Vstupy jsou v [tabulce referencí](ground-reference.csv). Použité zdroje a jejich odlišné definice jsou důležité pro interpretaci.

1. [Correlates of War, Inter-State War Data v4.0](https://correlatesofwar.org/wp-content/uploads/Inter-StateWarData_v4.0.csv) uvádí vojenská úmrtí za jednotlivé účastníky. Součet sloupce `BatDeath` podle `WarNum` zahrnuje i další spojence. Počet dní je inkluzivní rozpětí od prvního do posledního uvedeného data účasti. U starších válek se databáze mohou výrazně rozcházet, zejména u Íránu a Iráku.
2. [UCDP Battle-Related Deaths Dyadic v25.1](https://ucdp.uu.se/downloads/brd/ucdp-brd-dyadic-251-csv.zip) zahrnuje také civilisty zabité při bojích. Srovnává se s kombinací vojenských a přímých civilních úmrtí, která má podobný, stále však odlišný rozsah. Použity jsou sloupce `bd_low`, `bd_best`, `bd_high` pro dvojice 833, 840 a 14117. U Ukrajiny jde o součet let 2022–2024. V Gruzii a Karabachu nahrazuje druhou stranu v simulaci zahraniční účastník záznamu. Roční okno zahrnuje i období mimo aktivní boj.

Všechny varianty používají výchozí svět z ledna 2000. Název historického konfliktu označuje srovnávací případ. Liší se technika, hranice, cíle, vlády, koalice i začátek války. Ve hře se nepředepisuje konkrétní místo vylodění, délka války ani počet obětí. Okno končí po zadaném počtu dnů nebo sedm dní po míru, aby se uzavřela poslední léčba s možným úmrtím. Již běžící konflikt pokračuje z výchozího stavu. Historické prameny neposkytují srovnatelnou každodenní účast, zranění, zajetí a ztráty techniky pro všech devět případů. U těchto ukazatelů se ověřuje vnitřní bilance.

První zkušební varianta při 71denním srovnání Indie a Pákistánu vykázala 411 vojenských úmrtí proti 1 172 v COW. Při kontaktech menších jednotek a u mikrostátů zůstává původní základní koeficient 0,003. Při zapojení 1 000 až 10 000 vojáků na slabší straně se v první verzi plynule zvyšoval až na 0,0048. Jde o konzervativní pracovní nastavení pro celkové vyřazení z boje před rozlišením následků. Odvození absolutní pravděpodobnosti úmrtí jednotlivce by vyžadovalo změřenou délku skutečného kontaktu v historických datech.

## Výsledky párového porovnání

Počáteční hodnoty generátoru byly 2000, 42, 17, 81, 22, 95, 129, 382, 94 a 678. Každý scénář proběhl ve staré i nové verzi. V původní verzi vznikla bilance pozemních úmrtí odečtením samostatných hlášení ztrát mimo pozemní střety od součtu války. Nová verze sčítá přímo měsíční řádky front. Hodnoty v tabulce jsou mediány přes deset běhů. Míru úmrtnosti počítáme v každém běhu před určením mediánu.

| Ukazatel | Rusko a Čína proti USA před | Po | Indie proti Pákistánu před | Po |
| --- | ---: | ---: | ---: | ---: |
| Padlí na souši | 234 | 623 | 767 | 3 807,5 |
| Padlí celkem | 31 672 | 31 246 | 814 | 3 864 |
| Padlí na souši na 1 000 osobodnů | 0,139 | 0,394 | 0,107 | 0,415 |
| Dny ofenziv, součet po frontách | 18 | 77 | 0 | 74 |
| Dny na souši bez dvojího počítání souběžných front | 293,5 | 224 | 276,5 | 293 |
| Maximální počet v pozemním boji | 21 357,5 | 14 773 | 29 891 | 43 358,5 |

Počet padlých v pozemních střetech vzrostl v 19 ze 20 dvojic. Ve vzdálené válce se snížila typická doba účasti i počet souběžně bojujících. V hlavním běhu 2000 zůstalo datum příměří 27. října 2001 stejné, počet padlých na souši vzrostl z 1 043 na 2 356 a celkem z 32 015 na 34 281. Z toho bylo 23 586 příslušníků námořnictva. Ve čtyřech z deseti variant se fronty překrývaly. U Indie a Pákistánu se během deseti variant souběh regionálních front neobjevil a tři konflikty zůstaly k poslednímu dni zamrzlé. V kontrolním konfliktu Itálie a Vatikánu zůstal počet padlých nulový.

Před úpravou dostupnosti front byla absolutní kalibrace stále omezená. V okně Kargilu vzrostl počet vojenských úmrtí z pilotních 411 na 687 při referenci 1 172. U Iráku proti Íránu i Kuvajtu skončil první mandát bez kontaktu. V obou případech se tak nedá odhadovat riziko při boji. V pokusu s Falklandami a ve 45denním okně invaze do Iráku vznikly pouze ztráty mimo pozemní frontu. Etiopie s Eritreou už při startu bojovaly, report tedy zachycuje jen pokračování. U Ruska a Ukrajiny vzniklo 192 dnů pozemních bojů, pak dohoda o vzájemném uznání ukončila konflikt ještě v prvním roce. Přímé srovnání s tříletým součtem proto odráží také rozdíl trvání.

## Dostupnost front a přeprava pozemních sil

Příkaz `python3 scripts/ground-calibration.py --quick --jobs 4` opakuje devět srovnávacích scénářů, kontrolu Vatikánu a obě delší války s hodnotou generátoru 2000. JSON obsahuje první pozemní boj (`first`) i první kontakt všech druhů sil (`FirstContact`). V souhrnu `firstMarch` označuje první pozorovaný přesun pozemní jednotky na frontu. `firstAirlift` a `firstSealift` měří první příchod k otevřené bitvě, `peakAirlift` a `peakSealift` největší počet současně přítomných vojáků přepravených příslušným způsobem za všechny účastníky. Čekající, převážené, vracející se a čistě námořní síly do těchto maxim nevstupují.

- Pokud k vnitrozemskému cíli není zásobovací trasa, simulace hledá přístupné pohraničí na souvislém území protivníka. Politický cíl zůstává stejný. Další postup vyžaduje ovládnutí a zásobování předchozího území. Uzavřené oblasti a nárazníková pásma zastaví i dříve schválenou cestu.
- Pro izolovanou frontu lze využít vlastní letiště nebo povolený spojenecký přístup. Při tranzitu musí stanice sousedit s frontou a musí být dostupný příslušný terminál. Přeprava čerpá denní rozpočet, kapacitu dopravních letadel i prostor odletového a přijímacího letiště. Vojáci se oddělí z existující jednotky. Technika zabírá část nosnosti jako souhrnný náklad.
- Pracovní parametry počítají s 48 místy na připravený dopravní letoun denně před omezením zásobami. Vojenská přeprava využije nejvýše čtvrtinu denní kapacity terminálu. Pro konkrétní místo příjezdu se délka cesty počítá podle vzdálenosti s denním dosahem 4 500 km vzduchem, 650 km po moři a 120 km pro poslední pozemní úsek z tranzitní stanice. Jde o zjednodušení včetně přípravy. Jednotlivé lety, mezipřistání, průlet každým vzdušným prostorem a trasa konvoje se nesledují.
- První vlna výsadku může zahájit boj před dokončením celé přepravy. Společné předmostí má jediný rozpis přepravy a kapacitní limit. Letectvo přidělené této námořní operaci zajišťuje podporu. Samostatný letecký most na stejné předmostí se členům koalice neotevře. Při absenci nepřátelské flotily společná námořní výprava nemusí čekat na čtyři námořní střety. Stále potřebuje vlastní flotilu a jednotky, které skutečně dopluly. Při vyjednávání se odděluje oprávnění pokračovat v boji od oprávnění zahájit novou operaci. Probíhající přesun může odložit vypršení nevyužitého mandátu nejvýše do jednoho roku.

### Kontrola po změně tras před zavedením operačního plánování

Novější srovnání po zapojení plánovače je v [popisu plánování armád](army-planning.md).

Srovnání používá stejnou výchozí hodnotu 2000 a stejné časové okno pro každou dvojici. Počítají se dny s pozemním střetem, každý den nejvýše jednou. [Výsledky devíti historických scénářů](ground-comparison.csv) uvádějí také počty obětí podle stejné definice jako před úpravou.

| Scénář | Původní dny bojů | Dny po úpravě |
| --- | ---: | ---: |
| Irák proti Kuvajtu | 0 | 87 |
| Irák proti Íránu | 0 | 65 |
| Falklandy | 0 | 17 |
| USA proti Iráku | 0 | 7 |
| Rusko proti Ukrajině | 192 | 228 |
| Rusko a Čína proti USA | 150 | 137 |
| Indie proti Pákistánu, dlouhá varianta | 291 | 291 |

V testu Falkland dorazily první letecké posily 11. ledna, vylodění začalo 15. ledna. Ve 45denním testu USA proti Iráku se první výsadek dostal na frontu 9. února. V konfliktu Ruska a Číny s USA proběhly pozemní boje na spojenecké frontě v Polsku. V tomto běhu nedošlo k vylodění na americkém území. Mírová dohoda se posunula z 27. října 2001 na 23. února 2002. Z 38 223 vojenských úmrtí připadlo 2 217 na pozemní boje.

V další variantě stejné koaliční války (hodnota generátoru 17) proběhlo 1. března 2000 vylodění na Severních Marianách. Na frontě bylo současně až 19 938 vojáků přepravených po moři ze všech stran dohromady. V průběhu 220 dnů pozemních bojů zemřelo na souši 497 vojáků. Za celou válku simulace zaznamenala 33 411 vojenských úmrtí a mír 22. září 2001.

Vznik dostupné fronty sám o sobě nezaručuje odpovídající rozsah bojů. Například na Falklandách byla letecky dopravená obrana velmi malá a model zaznamenal jen dvě vojenská úmrtí. U Iráku proti Íránu skončila válka dlouho před koncem referenčního okna. Tyto výsledky nelze vydávat za ověření historické úmrtnosti.
