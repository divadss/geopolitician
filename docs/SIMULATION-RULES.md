# Obecná pravidla simulace

## Závazné zásady pro implementaci

Mechanika má být dostupná všude, kde pro ni existují věcné předpoklady. Dvě země se stejnými relevantními vlastnostmi mají mít stejné možnosti, náklady a rozdělení pravděpodobností. Jejich rozhodnutí a výsledky se mohou lišit. Pravidlo platí i pro regiony, nově vzniklé státy, jejich představitele, mezinárodní organizace a vztahy mezi nimi.

### Co patří do výchozích dat

| Druh údaje | Jak s ním pracovat |
|---|---|
| Skutečný stav ke dni startu | Ulož například hranice, věkové složení, rozložení mandátů, probíhající válku, stav zásob nebo existující přehradu. Identifikátor určuje, komu údaj patří. |
| Platný zákon, smlouva nebo závazek | Ulož obsah, účastníky, podmínky, lhůty a způsob změny či ukončení. Při splatnosti ověř, zda závazek stále platí a kdo za něj odpovídá. |
| Později zjištěný výsledek | Skutečné volby, datum krize, objem migrace nebo uzavření míru po startu patří do srovnávací řady. Běžný krok simulace nesmí tyto údaje číst jako pokyn, cíl ani minimální riziko. |
| Vynucený experiment | Zadaná válka, výpadek dodávky či zásah do počasí patří do výslovně zvoleného testu. Výchozí hra nesmí takový zásah zdědit. |

Datum příštích voleb může vyplývat z platné ústavy. Budoucí vítěz voleb z ní nevyplývá. Obdobně lze při startu evidovat už schválenou reformu s odloženou účinností. Hlasování, které se ve skutečnosti konalo až po startu, musí vzniknout ve hře podle obecných pravidel.

### Jak navrhnout společnou mechaniku

1. Popiš podmínky vzniku, průběhu a zániku bez názvu země. Zvaž, co se stane po změně režimu, hranic, zdrojů nebo členství v organizaci.
2. Použij existující stav a účetnictví. Chybějící vlastnost doplň s jednotkou, rozsahem a způsobem aktualizace. Chybějící údaj odliš od skutečné nuly. Při odhadu využij podobnost podle měřitelných vlastností.
3. Použij stejné vyhodnocení pro všechny způsobilé země. Zákon či schopnost musí být možné získat a pozbýt podle pravidel příslušné oblasti. Regionální účinky odvozuj z místních podmínek.
4. Odděl vznik problému, rozhodnutí aktérů a provedení. Kontroluj náklady, dostupné prostředky, reakce protistran a důvody, proč může děj skončit jinak. Náhodu používej jen tam, kde zůstává nejistota.
5. Zaznamenej příčinu výsledku a stav potřebný pro pokračování po načtení hry. Respektuj stávající [pravidla hráčského zobrazení](../AGENTS.md).

### Kdy je výjimka přípustná

Výjimka je krajní řešení. Nejdřív prověř, zda stačí parametry, vazba na konkrétní místo, právní pravidlo, smlouva nebo složení instituce. Jediný dnešní uživatel mechaniky není důvodem k výjimce. Samotné přesunutí seznamu zemí do katalogu či zavedení příznaku pojmenovaného podle státu problém neřeší.

Například skutečný přeshraniční energetický zdroj má konkrétní polohu a vlastníky. Rozdělení energie má počítat společná funkce podle podílů, kapacity vedení a platné smlouvy. Nutná jednorázová oprava chybně evidované hodnoty konkrétního registru může patřit do importu příslušné verze dat. Nesmí se opakovat jako herní událost.

U každé nezbytné výjimky zaznamenej v dokumentaci dotčené oblasti důkaz a důvod, proč společný model nestačí, přesně vymezená data a dopad, podmínku ukončení nebo přezkoumání a odkaz na test. U historických podkladů doplň také [evidenci rešerše](../data/research/PROGRESS.tsv). Bez obhajitelného důvodu použij obecný postup.

### Jak změnu ověřit

- **Přenos.** Přiděl stejné relevantní podmínky druhému státu, který původní specializaci neměl. Při stejném náhodném losu porovnej způsobilost a účinek. Pokud je los odvozen od ID, porovnej vypočtené pravděpodobnosti před losováním.
- **Zánik.** Odeber původnímu státu rozhodující podmínku. Zkontroluj ukončení účinku a vypořádání dříve vzniklých závazků.
- **Alternativní vývoj.** Změň příčinu před historickým datem a ověř, že se událost nemusí stát. Stejné příčiny musí fungovat i v jiném roce a po konci historických řad.
- **Nezávislost na budoucích datech.** Při stejném počátečním stavu, verzi parametrů a semenu změň nebo vynech pozdější srovnávací řadu. Výsledek běžné simulace musí zůstat stejný.
- **Plný svět.** Ověř běžný krok World 2000, uložení a načtení i související bilance. U pravděpodobnostních dějů porovnej více semen, různé typy států a země nepoužité k ladění. Shodné datum ve dvou bězích je podnět k prověření skutečné příčiny.

### Kontrola přímých podmínek

Před odesláním spusť `python3 scripts/test-world-autonomy.py` a `python3 scripts/world-autonomy.py --base origin/master`. CI blokuje nové přímé větvení podle země či regionu v projektech Simulation a Core i bez konkrétního letopočtu. Vstupy jako polohy, původní pravomoci a závazky ulož do dat s oddělenou logikou použití a zániku. U nových koeficientů ověř i dopad na země, které pravidlo nově využijí. Příklady a výsledky uvádí [kalibrace ekonomických pravidel](calibration/world-autonomy/economy.md).

## Společná pravidla pro World 2000

Číslování odpovídá [implementaci a kontrole plné simulace](calibration/world-autonomy/README.md). Při dalším rozšiřování zachovej výchozí stav světa a samostatné testovací scénáře. Odstraň původní zásah současně se zapojením náhrady, aby se dopad nezapočítal dvakrát.

### První etapa – odstranit zásahy s předem známým výsledkem

| Bod | Oblast | Pravidlo pro další vývoj |
|---|---|---|
| 1 | Historické řady | Oddělit načtení výchozího stavu od srovnávacích dat. Prověřit i skryté použití budoucích hodnot při interpolaci, například u migrace. |
| 2 | Energetika | Výpadek norských dodávek převést do testu. U všech dodavatelů počítat přerušení podle poruch, rezerv, domácí poptávky, sankcí a stavu tras. Dodávky obnovovat podle odstranění příčiny. |
| 3 | Zemědělství | Slovenskou neúrodu a etiopské sucho nahradit regionálním průběhem srážek, teplot, zavlažování a sklizně. Sdílené počasí může zasáhnout i sousední stát. |
| 4 | Strany a vlády | Rozkoly a sloučení v Japonsku a JAR odvodit z vnitřních frakcí, programové vzdálenosti, popularity a volebních pobídek. Po přesunu zachovat součet mandátů a znovu ověřit důvěru vládě. |
| 5 | Obchodní spory | Stížnost na clo či kvótu odvodit z doložené újmy, členství, nákladů řízení a vyhlídek na dohodu. Před podáním umožnit smír nebo stažení opatření. |
| 6 | Finanční krize | Nahradit kalendář šoků společným hodnocením problémových úvěrů, likvidity, rezerv, měnového financování a zahraniční expozice. Krize se přenáší skutečnými finančními vazbami. |
| 7 | Konec válek | U probíhajících konfliktů převzít dosavadní trvání, ztráty a rozjednané dohody. Historické hranice prvního možného míru nahradit stavem cílů, vyčerpáním a ochotou jednotlivých stran. |

### Druhá etapa – přenositelné instituce a smlouvy

| Bod | Oblast | Pravidlo pro další vývoj |
|---|---|---|
| 8 | Ústavní změny | Českou decentralizaci a bhútánskou reformu vést přes návrh, podporu, schválení, financování a zavádění. Po změně vlády může reforma pokračovat, ztratit podporu nebo se změnit. |
| 9 | Rozdělení moci | Kolektivní vládu, rotaci předsednictví, referenda a pravomoci regionů popsat nezávislými ustanoveními ústavy. Jiný stát může převzít pouze některá z nich. |
| 10 | Volby | Volební metodu, počet mandátů, prahy, obvody a vyhrazená místa odvodit z platného zákona. Při změně zákona uložit, od kterých voleb se použije. |
| 11 | Rodinná politika | Limity počtu dětí, pobídky i výjimky odvodit od přijaté politiky. Účinek závisí na vymahatelnosti, ceně bydlení a demografii. |
| 12 | Veřejné finance | Dluhovou brzdu vyjádřit rozpočtovým pravidlem s limitem, cyklickou korekcí a podmínkami dočasného pozastavení. |
| 13 | Zahraniční pomoc a dluhy | Obsah programu, oprávněné dluhy, souhlas věřitelů a rozpočet dárce použít pro libovolnou dvojici zemí. Stejnou částku vypořádat u obou stran. |
| 14 | Obranné závazky a základny | Do smluv uložit rozsah obrany, územní působnost, druhy povoleného využití, kapacitu a možnost odvolání souhlasu. Stejná pravidla použít i pro nově vzniklé aliance. |
| 15 | Státnost | Iniciativy a jejich podporu odvodit z místní autonomie, identity, zastoupení, příjmů a bezpečnosti. Další fáze podmínit jednáním, hlasováním a uznáním podle typu procesu. |

### Třetí etapa – schopnosti a dlouhodobý vývoj

| Bod | Oblast | Pravidlo pro další vývoj |
|---|---|---|
| 16 | Technologie | Rozlišit výzkum, průmyslovou výrobu, licenci či dovoz, výcvik a provozní připravenost. Dostupnost dronů i pokročilých čipů odvozovat z těchto předpokladů. |
| 17 | Armádní doktrína | Počáteční výcvik převzít z dat. Změny doktríny podmínit zkušenostmi, hrozbami, skladbou sil a dobou přeškolení. |
| 18 | Trh práce a migrace | Nábor cizinců a jejich návraty řídit nedostatkem pracovníků, rozdílem reálných příjmů, povoleními, náklady na bydlení a dostupnou dopravou. |
| 19 | Měnová politika | Pevný kurz, měnovou unii a zásahy centrální banky navázat na mandát, závazky, podporu členů a dostupné rezervy. |
| 20 | Kontrola dalších změn | Při kontrole změn v kódu i datech upozornit na nové vazby mezi konkrétní zemí, budoucím datem a účinkem. Rozlišit výchozí data, experiment a pravidlo běžné hry. Po každé etapě zopakovat srovnání v plném světě. |
