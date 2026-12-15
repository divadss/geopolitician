# Kde ve World 2000 nabídnout změny za kredity

> Původní návrh. V panelu země je zapojených všech 77 ukazatelů včetně dvanácti nových. Nákupní tlačítka na dalších místech mimo panel zůstala mimo rozsah úpravy. Aktuální pravidla popisují [Změny statistik za kredity](INTERVENTIONS.md).

Návrh pro živou hru. [Katalog](../src/WorldSim.Simulation/InterventionMarket.cs) obsahuje 65 ukazatelů, z toho 31 dostupných i pro regiony. [Editor přímo u čísla](../web/src/interventions.ts) dnes podporuje pět z nich. Hráč tak může v nabídce změnit nájemné, ale při čtení tabulky bydlení se o té možnosti nedozví.

## První vydání pro hráče

Přidal bych **20 dalších ukazatelů přímo do panelů**. Nabídka by tím vzrostla z 5 na 25. Ceny i účinky zůstanou podle [stávajících pravidel](INTERVENTIONS.md). Čísla v závorce udávají počet nových ukazatelů.

| Místo | Kam umístit ± | Co má hráč vidět před potvrzením |
|---|---|---|
| Ekonomika → Bydlení (3) | Počet bytů, index nájemného, index cen bydlení | Zemi nebo region a konkrétní index. Vedle podílu nákladů na příjmu nabídnout odkaz na nájemné. |
| Ekonomika → Trh práce (3) | Nezaměstnanost, počet volných míst, podíl kvalifikované pracovní síly | U nezaměstnanosti také změnu zaměstnanosti. U volných míst vysvětlit, že přijetí lidí řeší firmy. |
| Daně, veřejné finance a měna (3) | Sazba daně z příjmů, veřejný dluh, devizové rezervy | Sazbu v procentních bodech, částky s měnou. U dluhu zobrazit i aktuální poměr k HDP, pokud je dostupný. |
| Politika (4) | Podpora vlády, podpora vybrané strany, stabilita, korupce | U strany jméno, nové podíly stran a součet 100 %. Mandáty z posledních voleb se nemění. |
| Jídlo a energie (3) | Aktuální zásoba jídla, zásoba energie, celková výrobní kapacita elektráren | Oddělit sklad od spotřeby a kapacitu od skutečné výroby. U elektráren uvést, že změna platí pro celou zemi. |
| Veřejná bezpečnost (3) | Pocit bezpečí, důvěra v policii, důvěra v soudy | Jméno státu i při otevření z regionálního profilu. |
| Diplomacie (1) | Důvěra ke konkrétnímu partnerovi vedle dnešního mínění | Obě země a směr vztahu. Odlišit důvěru od mínění, které může spustit krizi. |

### Jak by vypadal nákup

| Česko · Politika | Podpora vlády |
|---|---|
| Změna | 42,30 % → **42,40 %** · +0,10 procentního bodu |
| Částka v kreditech | [10] [25] [50] **[100]** [Vlastní] |
| Zůstatek | 175 → 75 kreditů |
| | [Zrušit] [Potvrdit za 100 kreditů] |

Příklad používá ilustrační stav a výchozí cenu. Nabídnout oba směry a přímý zápis hodnoty. Při malém dopadu zobrazit dost číslic, aby byl rozdíl vidět. Pro úzké obrazovky použít spodní panel. Po potvrzení ponechat místo v tabulce, krátce zvýraznit změněnou hodnotu a nabídnout účtenku.

## Další místa, odkud otevřít stejný editor

| Kde hráč něco zjistí | Co nabídnout |
|---|---|
| Tematická mapa | Po výběru území zobrazit u aktuální vrstvy jeho hodnotu a ±. U hustoty vysvětlit změnu počtu obyvatel. U migračního salda nabídnout bydlení a pracovní místa. |
| Žebříčky zemí | Rozbalit řádek země u HDP, populace, dluhu, spokojenosti či stability. Pořadí dopočítat z výsledků. Souhrn federace nejdřív rozbalit na členské země. |
| Porovnání dvou zemí | Dvě samostatná tlačítka se jmény zemí u aktuálních hodnot nad grafem. Při otevření starého bodu grafu ukázat jen tehdejší hodnotu. |
| Zprávy a vysvětlení příčin | Pod zprávou o nedostatku jídla nabídnout zásoby a výnos sklizně. U drahého bydlení nabídnout nájemné a počet bytů. Vždy načíst dnešní hodnotu a ponechat původní zprávu beze změny. |
| Oblíbené země | Připnout kombinaci území a ukazatele, třeba nájemné v Praze. U každé položky zobrazit poslední hodnotu a otevřít nový náhled. |
| Vyhledávání Ctrl+K | Dotaz „Polsko železnice“ nabídne kvalitu a pokrytí. Dotaz „Česko mínění Slovensko“ předvybere oba státy v zadaném směru. |
| Zůstatek kreditů | Přidat „Co můžu změnit za 100 kreditů?“ s možností zadat vlastní částku. U vybraného území ukázat dostupné změny podle skutečného ceníku. |

## Kam umístit zbylých 40 ukazatelů katalogu

| Panel | Další položky |
|---|---|
| Ekonomika a měna | Nominální a reálné HDP, mzdový násobek, produktivita, úroková sazba měny |
| Obyvatelstvo | Hustota, násobky porodnosti a úmrtnosti, podíl městského obyvatelstva |
| Politika | Loajalita, legitimita, kontrola médií, politická soutěž, tlak na reformy |
| Společnost a služby | Kvalita správy, životní úroveň, důvěra podniků a domácností, sociální mobilita, pokrytí vzděláváním a zdravotní péčí, dostupnost místních služeb |
| Rozvoj a životní prostředí | Technologie, postup k milníku, znečištění, vodní stres, dostupnost přírodních zdrojů |
| Diplomacie a obchod | Reputace, obchodní otevřenost, úprava celní sazby |
| Jídlo a energie | Násobek výnosu sklizně, těžební kapacity ropy, plynu a uhlí, energetická účinnost |
| Doprava | Auta na tisíc obyvatel, kvalita a pokrytí dálnic, kvalita a pokrytí železnic |

U násobků zobrazit skutečný cíl, například „Výnos sklizně × 1,02“. U již zveřejněné sklizně by se zobrazila jen akce „Upravit výnos“, která otevře samostatný editor násobku.

## Dvanáct nových statistik pro další vydání

Tyto zásahy vyžadují doplnit simulaci. Tabulka uvádí návrh jednoho kladného kroku za 100 kreditů na uvedeném cíli. Záporný krok u násobků dělí stejným faktorem. Ceny jsou herní návrh k vyzkoušení. U územních zásahů zachovat přepočet podle výchozího podílu regionu.

| Panel a cíl | Navržený krok | Jak se projeví |
|---|---:|---|
| Migrace · stát | Měsíční limit přijetí × 1,005 | Platí při příštím rozdělování míst. Nadále rozhoduje poptávka, bydlení a povolení. |
| Migrace · region | Atraktivita pro stěhování +0,2 bodu ze 100 | Vstoupí do volby cíle. Přistěhovalec musí současně odejít z jiného místa. |
| Bydlení · region | Kapacita bytové výstavby × 1,005 | Ovlivní tempo dokončování bytů, výstavba dál vyžaduje investice. |
| Školství · region | Kapacita pro nové žáky × 1,005 | Zohlední se při dalším zápisu. Učitelé a financování zůstávají omezením. |
| Zdravotnictví · region | Personální kapacita péče × 1,005 | Změní dostupné úvazky při příštím výpočtu. Dál platí omezení prostor a rozpočtu. |
| Cestovní ruch · region | Nabídka lůžkonocí × 1,01 | Změní kapacitu ubytování. Obsazenost a tržby určí skutečný zájem. |
| Doprava · konkrétní spoj | Počet nabízených míst × 1,01 | Změní nabídku sedadel v daném směru. Oba terminály musí mít místo. |
| Terminály · konkrétní přístav | Kapacita překládky jídla × 1,01 | Změní maximální objem v jednotné herní jednotce jídla. Nevytvoří zásoby. |
| Energie · region | Přenosová kapacita sítě × 1,005 | Mění limit přenosu. Vyrobené množství a odběr vypočte trh. |
| Banky · stát | Přirážka k úroku nových úvěrů +0,05 procentního bodu | Ovlivní nově poskytnuté úvěry. Dříve sjednané sazby zůstanou v platnosti. |
| Práce · stát | Kapacita rekvalifikací × 1,01 | Ovlivní počet dostupných míst pro zájemce. Dokončené rekvalifikace zůstanou v historii. |
| Politika · strana | Podíl aktivních členů +0,2 procentního bodu | Přesun mezi aktivními a neaktivními členy zachová celkový počet členů. |

Začal bych **lůžkonocemi, školními místy a překládáním jídla v přístavu**. Hráč u každého vidí kapacitu i její využití. U přístavu a spoje musí objednávka jednoznačně identifikovat konkrétní objekt. Historická lokalita bez aktivního provozu v simulaci zůstane pouze informativní.

## Pravidla pro všechny vstupy

- Jedna změna má stejnou cenu z mapy, profilu i žebříčku. Sazby a dostupnost určuje server. Načítat náhled až po otevření editoru, nikoli pro každý řádek tabulky.
- V náhledu zobrazit cíl, aktuální hodnotu, přímou změnu, cenu, zůstatek a případně dobu platnosti. Budoucí výsledky trhu, migrace či voleb neslibovat. Uzavřené měsíce, volební výsledky a historické údaje zachovat.
- V pauze lze připravovat návrhy. Potvrzení povolit přihlášenému hráči v běžícím živém světě. V archivu ponechat jen historii. Při zastaralé ceně nebo změně cíle vyžádat nové potvrzení.
- U údajů dostupných až po první uzávěrce uvést „Dostupné od 1. února 2000“. Pokud v dané zemi chybí příslušná služba, neslibovat datum zpřístupnění.
- Při nulovém účinku, nepřípustném rozsahu, společné měně či společném clu vysvětlit konkrétní překážku a nic neúčtovat. U společných pravidel blokovat pouze zásah do příslušné sazby.
- Ověřit shodnou cenu a výsledek ze všech míst, jedinou útratu při opakovaném odeslání, zachování změny po načtení uloženého světa a její účinek při běžném simulačním kroku.
