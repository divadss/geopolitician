# Světová válka ve World 2000

Pravidla platí pro mezinárodní konflikty ve všech regionech. Hra sama rozhoduje o vyslání jednotek, průběhu bojů a konci války. Zadání určuje vyhlášení války a sedm partnerů v původním scénáři nebo třináct v rozšířeném. Politická rozhodnutí ani výše ztrát nemají předepsaný výsledek.

## Co ovlivňuje průběh války

### Dosah a kapacita výsadku

Výpočty jsou v `OverseasCalendar.Projection`, `OverseasCalendar.Theatre` a v denním rozvrhu přepravy v `OverseasCalendar`.

1. Hlídkové čluny přispívají k pobřežní přepravě s klesajícím přírůstkem.
2. Oceánský doprovod vyžaduje připravené bojové lodě. Korvety přispívají jen částí.
3. Ze složení dostupné flotily se počítá přepravní tonáž. Katalog nerozlišuje všechny typy výsadkových lodí, jde tedy o odhad kapacity.
4. Mužstvo a náklad sdílejí místo. Již naložené výpravy snižují další volnou kapacitu.
5. Spotřeba paliva, vytrvalost a počet zásobovacích plavidel omezují délku samostatného úseku.
6. Fungující námořní základna může rozdělit plavbu na dva úseky. U zahraniční základny musí platit dohoda a hostitel ji musí kontrolovat.
7. Místní civilní přeprava pomáhá na krátkých trasách a do vzdálenosti 800 km postupně mizí.

### Výběr pobřeží a námořní převaha

8. Každé velení aktualizuje námořní převahu podle vlastních schopností a obrany cíle.
9. Delší plavby vyžadují doprovod, který omezuje i velikost nákladu.
10. Souběžné operace dělí dostupnou tonáž, eskortu a zásobovací lodě.
11. Opotřebení přepravy a nedostatek dílů snižují další výkon.
12. Při výběru pobřeží se předem hodnotí vzdálenost, síla obrany a možnost dopravy. Přesná cesta se ověřuje při nakládce.
13. Silně bráněný břeh vyžaduje větší první vlnu a příznivější situaci na moři.

### Samostatné územní výpravy

Při otevření války se konkrétní územní cíl porovná s původním výběrem fronty. Přesměrovat lze jen dosud nepoužitý plán bez příměří, rozkazů na cestě nebo bojové historie. Předpokladem je sousední kontrolované území, platný přístup přes spojence nebo pobřeží a vlastní přístav s flotilou. Vytvoření plánu samo nepřemístí jedinou jednotku. Přeprava, místní obrana a zásobování se vyhodnocují v běžném denním kroku.

Samostatná vyhlášení s konkrétním územním cílem mají vlastní plán výpravy i tehdy, když více států žádá stejnou oblast. Spojenci ve společném vyhlášení si ponechávají společné velení. U slučitelných výprav bez územních cílů se nové námořní velení vybírá podle dostupné flotily, přístavu a oprávnění. Zavedená výprava si ponechá svou trasu a rozpracované konvoje.

Pozemní boj sám nevyčerpá námořní ani leteckou kapacitu země. Při souběhu pojmenovaných výprav se pořadí vyhodnocení denně střídá podle semene simulace. Jeden hlavní námořní střet vystavuje boji nejvýše 22 % lodí, takže velká flotila může pokrýt až čtyři taková střetnutí. Aktivní konvoje zvyšují pravděpodobnost kontaktu v dosahu loďstva. Ztráty dál určuje skutečná účast, technika a výsledek střetu. U dalších přepravních vln mají přednost připravené zálohy. Podíl záloh ponechaných doma se počítá stejně jako při pozemním přesunu.

Pokud země vede výhradně vzdálené útočné operace, připravuje nejvýše jednu další směnu za vojáky, kteří skutečně vyrazili. Čekání na přepravu ani pozastavená výprava nezvyšují počet nově povolaných. Do limitu se započítají už mobilizovaní. Národní obrana, pozemní hranice s protivníkem, okupace vlastního území nebo příprava před vypuknutím války tento dodatečný limit vylučují. Počet nově povolaných dál omezují rozpočet, dostupné zálohy, technika a výcvik.

### Okupace a návrat území

Pravidla sdílejí `OccupationSecurity`, `FormationDeployments`, `TerritorialControl` a `FieldOperations.Access`.

14. Potřebná posádka roste s populací, rozlohou a odporem obyvatel.
15. Přítomnost vyžaduje vojáky na místě. Plující, vracející se a pochodující oddíly ji nezvyšují.
16. Vítězný výsadek zůstane do zápisu okupace a uvolňuje přebytečné oddíly podle potřeby posádky.
17. Nedostatečné zásobování a narušení správy zhoršují schopnost oblast udržet.
18. Ztráty při odporu obyvatel se odečítají z konkrétní místní jednotky včetně výsadků.
19. Dlouhodobý výpadek posádky obnoví původní kontrolu. Doplnění ji před zhroucením může stabilizovat. Za probíhající bitvy rozhoduje boj.
20. Protiútok může proběhnout i na místní spojenecké frontě souběžně s jinými operacemi. Zachovává místní účastníky.

### Cíle a základny

21. Průzkum ověřuje skutečného správce letiště a přístavu.
22. Letecké velení vyřazuje zastaralé informace o převzatých základnách.
23. Ověření platí i pro zprávy převzaté od spojenců.
24. Před misí se kontroluje existence aktuálního cíle. Dočasné molo výsadku může patřit protivníkovi i na vlastním pobřeží.
25. Obsazená domácí základna ztrácí aktivní personál v registru. Po osvobození vyžaduje opětovné obsazení jednotkami.

### Obrana a ztráta základny

26. Ostraha využívá místní podíl policie a přítomný obslužný personál. Zpomaluje postup bez vytvoření nové pěchoty.
27. U izolovaných regionů bez pozemního spojení s vlastní zemí má ochrana základny větší váhu.
28. Volné námořní a letecké jednotky z obsazené základny hledají dosažitelnou domácí stanici a cestují po vypočtené trase.
29. Personál bez únikové trasy vstupuje do evidence zajatců a jejich návratu.
30. Ohrožená technika se odvozuje od místního vybavení, přítomných obsluh a možnosti evakuace.

### Válečné cíle

31. Omezená operace po změně mandátu započítává pouze nové dny kontaktu.
32. Také námořní cíl má výchozí stav počtu dnů při změně mandátu.
33. Oslabení protivníka a zisky omezené operace se hodnotí proti výchozí situaci. Místní vítězství přísluší účastníkům dané fronty.
34. Ústup od dosud nesplněných ambicí zvyšuje náklady na prestiž a snižuje podporu.
35. Význam ztráty vychází z podílu obyvatel, výstupu, kapacity základen, polohy hlavního města a oddělené správy. Příznaky sídel ve scénáři pocházejí ze stávajícího katalogu mapy.
36. Protiútoky se započítávají jednou za region. Po zániku okupace se neposuzuje uzavřená vítězná bitva jako trvalá držba.

Po denním zápisu okupace se územní skóre porovná se skutečným držitelem. Sporný výsledek nedovoluje vyhodnotit cíl jako splněný. Po 30 dnech se přezkoumá, zda konkurenční nároky stále podpírá posádka. Zánik konkurenčního nároku sám o sobě nestačí k okupaci. Hra ověří i výsledek bitvy a vojáky zbývajícího vítěze.

Od 30. dne se při měsíční revizi započítává i neúspěšná příprava územní operace bez kontaktu. Vojáci na cestě, bojující fronta nebo měřitelný postup tuto podmínku ruší. Čtyři až šest neúspěšných revizí podle podpory a vyčerpání bez připraveného místa vylodění nebo osm s ním mohou vést k omezení cíle. Vyjednávání a uzavření míru probíhají samostatně.

### Pozemní válka

37. Uvolnění záloh reaguje na aktivní kontakt a kapacitu zásobovacích cest.
38. Rozsah povolávání upravuje válečné úsilí a dostupnost důstojníků.
39. Naléhavost spojenecké pomoci ovlivňuje nasazení. Samotné označení dosud neaktivní fronty bez protivníka či aktuálního varování nestačí k vyslání spojenců.
40. Šířka kontaktu a kapacita linie se mohou zvětšit s délkou bojů, dostupnými zálohami a dodávkami.
41. Dostatek lidí, tras, zásob a nízká únava umožňují dřívější postup několika směry.
42. Druhá obranná linie využívá skutečně přítomné, zásobené a neizolované rezervy.
43. Střídání reaguje na stres a únavu. Dlouhý boj bez dostatečného vystřídání zvyšuje opotřebení.

### Obchod, výroba a obnova

44. Námořní obchod odmítá přepravu mezi aktivními protivníky včetně partnerů. Po odchodu z války se vztahy při dalším výpočtu přehodnotí.
45. Pojistné reaguje na válečný tlak a na námořní střety v posledních 45 dnech.
46. Závislost zbrojní výroby na zahraničních vstupech zvyšuje citlivost na narušení dovozu.
47. Naložené výpravy spotřebovávají díly a palivo.
48. Zatížení dopravy se přenáší mezi dny. Předchozí pokrytí potřeby dílů ovlivňuje produkci.
49. Konverze průmyslu a mobilizace mění využití civilního kapitálu a práce.
50. Nahromaděné neopravené škody zpomalují první roky obnovy podle stavu dopravní a energetické sítě.

## Kalibrace

Použitý příkaz po sestavení Release je `dotnet src/WorldSim.Cli/bin/Release/net11.0/WorldSim.Cli.dll front-audit data/scenarios/00-world.json 90 2000 --losses CHN TWN`. Další dvě dvojice se zadávají stejným způsobem.

| Dvojice | Dny pozemního kontaktu z 90 | Maximum A na zemi | Vojenská úmrtí obou stran |
| --- | ---: | ---: | ---: |
| CHN – TWN | 77 | 96 305 | 8 188 |
| PRK – USA | 0 | 0 | 225 |
| RUS – UKR | 81 | 133 943 | 11 481 |

Při prvním pokusu dosáhl součet jednotlivých maxim spojeneckých oddílů ve scénáři PRK – USA 343 781 osob bez pozemního kontaktu. Po zpřesnění reakce na neaktivní frontu klesl na nulu. Spojené státy si zachovaly vlastní obranu. V průlivu po zpřesnění místní přepravní kapacity zůstalo vylodění možné. U pozemního scénáře se počet dnů kontaktu ani vojenských úmrtí proti prvnímu pokusu nezměnil.

Koeficienty představují herní aproximace. Zkoušky ověřují mezní chování, průchodnost tras a účetní vazby. Neposkytují statistický odhad ztrát ve skutečném konfliktu.

## Tříletá zkouška v plné simulaci

Na začátku scénáře World 2000 vyhlašuje v testu Rusko válku USA s Čínou, KLDR, Indií a Brazílií. Na straně USA vstupují Polsko, Jižní Korea a Japonsko. Hra pak postupuje 1 096 dní do 1. ledna 2003. Oba běhy používají stejný výchozí seznam, původní hodnoty jsou z revize `4b5b9a0`. Statistika zahrnuje jen sledovaný konflikt. Nepřímá úmrtí se počítají až do konce simulace včetně následků po míru.

| Ukazatel | 2000 před | 2000 po | 42 před | 42 po |
| --- | ---: | ---: | ---: | ---: |
| Mír | 10. 11. 2001 | 12. 1. 2002 | 26. 5. 2001 | 15. 12. 2001 |
| Země za celé období | 24 | 24 | 26 | 26 |
| Dny s pozemním střetem | 487 | 273 | 369 | 294 |
| Maximum souběžných pozemních střetů | 8 | 6 | 5 | 7 |
| Vojenská úmrtí | 102 250 | 81 043 | 51 515 | 71 072 |
| Přímá civilní úmrtí | 22 036 | 23 992 | 15 854 | 20 841 |
| Nepřímá úmrtí | 21 006 | 13 582 | 16 907 | 11 255 |
| Úmrtí celkem | 145 292 | 118 617 | 84 276 | 103 168 |

Součet světového reálného výstupu v 36 měsíčních závěrkách pro semeno 2000 je o 3,32 % nižší než v kontrolním světě bez zadané války se stejným semenem. Rozdíl zahrnuje i další následné odlišnosti vývoje světů.

Denní evidence doložila posádku každý den okupace Guamu (383 dní), Kaliningradské oblasti (289 dní) a Amapá (197 dní). Ve druhé variantě klesl počet evidovaných misí vlastní koalice proti přístavům a letištím v jí okupovaném regionu z 61 na nulu. V obou bězích se shodují měsíční součty vojenských i přímých civilních úmrtí se součty účastníků. Kontrola přidělení výzbroje pokryla dohromady 154 756 skupin techniky v denních záznamech.

### Zjištění před druhým kolem kalibrace

- První den výsadku na Guam měla v jedné variantě obrana na linii 0 lidí a ve druhé 4 944. Výsledkem byl jeden den odporu proti 159 dnům. Je potřeba sledovat dostupnost místních záloh a dobu příjezdu pomoci.
- Poslední pozemní střet nastal 2. listopadu, respektive 22. prosince 2000. Poté stále probíhaly námořní boje a 1 695, respektive 1 222 bombardování. V roce 2001 omezovala ruské pozemní operace nízká podpora mandátu a výsadky na Aljašce nepříznivá situace na moři nebo přeprava. Indie v obou bězích zůstala bez pozemního nasazení v tomto konfliktu.
- I při obsazení Guamu se americký obranný cíl plnil téměř na 100 %. Pro vyhodnocení přiměřenosti místní reakce je potřeba sledovat strategickou hodnotu ztracené základny odděleně od ohrožení státu jako celku.

## Druhé kolo kalibrace

### Co se změnilo

1. **Obnova bojů.** Po neúspěšném pokusu o osvobození okupovaného ostrovního území může vzniknout další operace s novým identifikátorem. Velení kontroluje stav okupace, přístup, dostupné jednotky a dobu potřebnou k přeskupení. Opakované neúspěchy a vyčerpání čekání prodlužují.
2. **Přeprava spojenců.** Státy, které vyhlásily válku společně, mohou využít týl svého partnera pro konkrétní aktivní bitvu. Hostitel musí mít alespoň neutrální postoj. Sankce hostitele, nepřátelství a přerušení bojů souhlas blokují. Každý úsek přepravy stále vyžaduje volnou kapacitu. Obecné dohody o tranzitu se posuzují zvlášť.
3. **Válečný mandát.** Dvě měsíční hodnocení s podporou pod 20 % vedou u útočníka k ochotě jednat, pokud se cíl plní na méně než 75 %, hrozba nedosahuje 45 % a postup vázne alespoň tři měsíce nebo vyčerpání dosáhlo 30 %. Přežití státu má přednost. Partneři přezkoumají svůj postoj samostatně. Mír nadále vyžaduje dohodu.
4. **Obranný cíl.** Ztráta kontroly nad nejhůře postiženým izolovaným dopravním uzlem ubere z plnění územní obrany až 22 procentních bodů. Výpočet vychází z aktuální kontroly. Po navrácení území srážka zaniká. Ztráta malého ostrova tak ovlivní obranné rozhodování, zatímco ohrožení celé země nadále závisí na podílu obyvatel, hospodářství a základen.
5. **Obrana ostrovů.** Po třech dnech střetů na moři mohou strategické ostrovy získat ochranu i mezi jednotlivými hlášeními rozvědky. Od posledního kontaktu může uplynout nejvýše 45 dní. Požadavek na preventivní hlídky je omezen na 0,2 % aktivních sil na uzel a 0,8 % na příslušnou kampaň. Čerstvá výstraha má přednost. Při hodnocení obrany se převezená jednotka počítá až po příjezdu a pouze v cíli.
6. **Souběžné fronty.** V intenzivní koaliční válce po 30 dnech aktivity probíhá kontrola dalších přechodů i v polovině měsíce. Záleží na dostupných zálohách, zásobování, pravomoci velitelství a tlaku na stávající pozice. Připravená záloha může zkrátit první přeskupení ze 60 až na 30 dní. Nová kontrola nepřidává další losování vstupu států do války.

Hranice podpory, váhy území, velikosti hlídek a doby přeskupení jsou parametry modelu. Plánování nevyžaduje konkrétní stát, cílový počet front, rok ukončení ani počet obětí.

### Kontrolní konflikty

V každém případě jde o 90 kroků ve World 2000 se semenem 2000. Úmrtí zahrnují vojáky všech účastníků příslušné války. Den s bojem vyžaduje kladnou dobu boje alespoň v jednom pozemním sektoru.

| Konflikt | Dny s bojem před | Po | Vojenská úmrtí před | Po |
|---|---:|---:|---:|---:|
| Čína a Tchaj-wan | 77 | 77 | 8 188 | 8 188 |
| Rusko a Ukrajina | 81 | 81 | 11 481 | 11 481 |
| KLDR a USA | 0 | 13 | 225 | 594 |

Třetí případ otevřel regionální boje na Korejském poloostrově. Vylodění v USA nenastalo. Výsledky po prvním ladění a po konečné úpravě evidence místa obrany byly ve všech třech případech stejné.

### Opakování světové války

Každý běh zahrnuje 198 zemí a 1 096 denních kroků od začátku roku 2000 do 1. ledna 2003. Rusko zahajuje válku proti USA. Partneři Ruska jsou Čína, KLDR, Indie a Brazílie. Na straně USA začínají Polsko, Jižní Korea a Japonsko. Srovnání vychází z předchozího kola se stejnými počátečními koalicemi a semeny. Čísla se vztahují pouze k této válce, včetně následných nepřímých úmrtí do konce měření.

| Ukazatel | 2000 před | 2000 po | 42 před | 42 po |
|---|---:|---:|---:|---:|
| Země zapojené během války | 24 | 24 | 26 | 26 |
| Datum míru | 12. 1. 2002 | 12. 5. 2001 | 15. 12. 2001 | 26. 5. 2001 |
| Dny s pozemními boji | 273 | 375 | 294 | 303 |
| Z toho od 1. 1. 2001 | 0 | 43 | 0 | 0 |
| Dny se čtyřmi či více souběžnými boji | 138 | 192 | 135 | 158 |
| Nejvíce souběžných pozemních bojů | 6 | 8 | 7 | 9 |
| Poslední pozemní boj | 2. 11. 2000 | 12. 2. 2001 | 22. 12. 2000 | 31. 12. 2000 |
| Další dny do míru | 436 | 89 | 358 | 146 |
| Další bombardování v tomto období | 1 695 | 331 | 1 222 | 711 |
| Maximum indických vojáků na bojujících liniích | 0 | 151 382 | 0 | 142 691 |
| Vojenská úmrtí | 81 043 | 143 696 | 71 072 | 112 606 |
| Přímá civilní úmrtí | 23 992 | 26 331 | 20 841 | 20 085 |
| Nepřímá úmrtí | 13 582 | 15 229 | 11 255 | 11 869 |
| Úmrtí celkem | 118 617 | 185 256 | 103 168 | 144 560 |

Indické jednotky se nacházely na zemi v místě aktivní bitvy 339 a 296 dní. Do maxima se započítávají nasazené jednotky se shodným regionem i identifikátorem bitvy. Skutečně střílet mohla pouze část kontingentu. V obou bězích se uplatnila letecká i lodní přeprava.

V hlavním běhu se na Guamu v červenci nacházelo 4 944 amerických vojáků a výsadek se neuskutečnil. Ve variantě 42 začínala obrana se 4 944 vojáky a bojovala 177 dní. Ke ztrátě Guamu tentokrát nedošlo. Integrační test proto samostatně ověřil, že obsazení sníží plnění obranného cíle pod 80 % a po obnovení kontroly se vrátí nad 99 %.

Rusko v obou případech ztratilo mandát k dalšímu útoku při hodnocení 1. března 2001 a zůstalo otevřené míru. V hlavním běhu proběhl poslední pozemní boj v Pomořském vojvodství. Ve variantě 42 skončil na Silvestra ve Francouzské Guyaně před odchodem Francie z koalice. V této variantě již další pozemní fronta nevznikla. Námořní kontakt skončil 28. a 29. března, bombardování v obou případech 31. března.

Součet reálného světového výstupu v 36 měsíčních závěrkách hlavního běhu byl o 2,60 % nižší než v kontrolním světě bez zadané války se stejným semenem. Rozdíl zahrnuje i další změny mezi světy. Ve všech 594 dnech okupace sečtených přes regiony a varianty byla přítomná posádka. Počty vojenských a přímých civilních úmrtí souhlasily se součty účastníků. Kontrola přidělení výzbroje pokryla 208 927 denních záznamů skupin techniky.

Tyto dvě varianty dokládají fungování mechanismů. Neurčují pravděpodobnost války ani spolehlivý rozsah ztrát. K širšímu historickému srovnání by se hodilo ověřit zejména udržitelnost velkých zámořských kontingentů a délku bojů po odchodu místních spojenců.

## Třetí kolo kalibrace

### Výdrž obránců a souběh bojů

Při rozhodování o odchodu partnera rozlišuje `CoalitionSettlement` popularitu kabinetu, podporu účasti ve válce a skutečný boj o vlastní region. Nedávný kontakt vyžaduje aktivní bitvu, alespoň jednu hodinu boje a záznam nejvýše sedm dní starý. Pokud má obrana podporu alespoň 30 %, vláda alespoň 15 % a vyčerpání v této válce nedosáhlo 55 %, samotný propad popularity neukončí boj. Stále lze vyjednat samostatné příměří. Celospolečenská únava stále ovlivňuje souhlas s mírem, ale sama o sobě neznamená vyčerpání konkrétní obrany. Výjimkou z ochrany je i ztráta pravomoci pokračovat, odchod sponzora nebo přijetí společné dohody.

Při výběru směru v `SecuritySimulation.Coalitions` se posuzují všechna sousední východiska do cílového regionu. Pokud je první přechod odříznutý, může posloužit jiný. Každý cíl dostane v dané kontrole jediný pokus. Pravděpodobnost druhé osy zohledňuje volnou kapacitu velení. Pokud se dřívější postup ještě nepodařilo zásobit, může na jiné hranici zasáhnout vlastní místní záloha minimálně 6 000 vojáků v regionech se zásobovací kapacitou alespoň 65 %. V takovém případě se povolí jen jeden nový směr do další kontroly. Útočící země musí mít oprávnění k útoku. Obránce nemusí mít oprávnění zahájit vlastní ofenzivu, aby bylo možné bojovat na jeho území. Při ztrátě pravomoci zahájit další útok může země s obranným mandátem usilovat jen o návrat vlastního území. Pořád musí mít zálohy, financování a průchodnou trasu.

### Přeprava a zásobování

- `BridgeTransport` sdílí kapacitu pravidelných leteckých a námořních tras přes dostupné terminály mezi všemi souběžnými frontami jednoho státu. Pro přepravu na pláž zůstávají v platnosti samostatná pravidla vylodění.
- Kapacita pro nové posily se snižuje o budoucí zásobování již vyslaných jednotek. Doba obratu zahrnuje cestu tam a zpět a jeden den obsluhy. Pozemní část cesty nespotřebovává čas letadel a lodí. Mechanizované jednotky mají vyšší spotřebu.
- Pro trvalou obsluhu je vyhrazena čtvrtinová rezerva nad plánovanou spotřebou již přítomných jednotek, nejvýše do volné kapacity. Po příchodech a staženích se ověří skutečná potřeba. Při nedostatku přepravy se zásilky příslušného druhu krátí poměrně. Neodeslaný náklad nevytvoří zásobu ani výdaj. Ostatní druhy dopravy mohou dál fungovat.
- Propočet používá 0,15 t na letecké místo, 1,5 t na lodní přepravní jednotku a nárok na zásobování nejméně 22 kg na osobu a den. Příspěvek civilních lodí k pravidelnému zásobování je omezen kapacitou námořního doprovodu.
- Ve třetím kole katalog ještě sdružoval lehké a dálkové transportní letouny. Tehdejší výpočet odečetl stroje vyčleněné na tankování, zohlednil dostupnost techniky, palivo a výcvik. Pro pravidelnou přepravu se uvažuje 8 % až 30 % zbývajícího parku podle výcviku a dalších 22 procentních bodů při strategické způsobilosti. Místa se dělí mezi cestující a náklad. Jde o předpoklady simulace, nikoliv soupis konkrétních typů strojů.
- V počátečním stavu klesla denní kapacita před omezeními konkrétní trasy u Indie z 54 144 na 8 327 míst, u USA ze 79 632 na 31 088 a u Číny ze 141 936 na 22 809. Žádný z těchto států nemá vlastní pravidlo.

### Devadesátidenní kontroly

| Konflikt | Dny s bojem před | Po | Vojenská úmrtí před | Po |
|---|---:|---:|---:|---:|
| Čína a Tchaj-wan | 77 | 77 | 8 188 | 8 188 |
| Rusko a Ukrajina | 81 | 81 | 11 481 | 11 324 |
| KLDR a USA | 13 | 14 | 594 | 620 |

Stejné semeno 2000, stejných 90 kroků a totožné výchozí podmínky umožňují odlišit změnu nasazení od vlivu jiného zadání. Ztráty nejsou cílovou veličinou rozhodování jednotlivých států.

### Opakování původního zadání

| Ukazatel | 2000 před | 2000 po | 42 před | 42 po |
|---|---:|---:|---:|---:|
| Dny pozemních bojů | 375 | 317 | 303 | 393 |
| Z toho od 1. 1. 2001 | 43 | 0 | 0 | 90 |
| Poslední pozemní boj | 12. 2. 2001 | 16. 12. 2000 | 31. 12. 2000 | 31. 3. 2001 |
| Nejvíce souběžných bojů | 8 | 7 | 9 | 9 |
| Maximum indických vojáků na bojujících liniích | 151 382 | 65 799 | 142 691 | 65 662 |
| Vojenská úmrtí | 143 696 | 129 698 | 112 606 | 140 189 |

Při semeni 42 vydržela obrana Francouzské Guyany do 31. března 2001. Mezi posledním pozemním bojem a mírem uplynulo 49 dní oproti původním 146. Při semeni 2000 zvítězili obránci v poslední bitvě na polském území 16. prosince. Po ní válka pokračovala dalších 154 dní včetně námořního kontaktu do 28. března. Obě války skončily 19. května 2001. Pro běžnou hru neexistuje minimální délka bojů ani povinný počet souběžných front.

### Rozšířená světová válka

Do úvodní sestavy útočníků přibyly Írán, Mexiko, Egypt a Jihoafrická republika. Obránce doplnily Austrálie a Argentina. Jinak platí stejné zadání, 198 zemí a 1 096 dní od začátku roku 2000. Sloupec před zachycuje plný běh se stejnými patnácti výchozími zeměmi ještě před třetím kolem úprav.

| Ukazatel | 2000 před | 2000 po | 42 po |
|---|---:|---:|---:|
| Zapojené země | 29 | 29 | 31 |
| Datum míru | 31. 3. 2001 | 2. 6. 2001 | 14. 4. 2001 |
| Poslední pozemní boj | 28. 2. 2001 | 16. 4. 2001 | 28. 2. 2001 |
| Dny s pozemními boji | 391 | 438 | 363 |
| Z toho od 1. 1. 2001 | 59 | 106 | 59 |
| Dny s alespoň 10 souběžnými boji | 255 | 303 | 268 |
| Nejvíce souběžných bojů | 23 | 20 | 25 |
| Linie s alespoň jedním střetem | 27 | 40 | 35 |
| Součet dní bojů přes všechny linie | 5 123 | 5 502 | 5 187 |
| Nejvíce lidí přímo v boji za den | 1 843 679 | 705 441 | 867 762 |
| Indie na bojujících liniích, maximum | 601 761 | 61 835 | 43 567 |
| Z toho letecky, samostatné maximum | 501 463 | 39 511 | 30 855 |
| Vojenská úmrtí | 762 445 | 210 979 | 254 947 |
| Přímá civilní úmrtí | 40 168 | 38 910 | 38 375 |
| Nepřímá úmrtí do konce sledování | 31 776 | 24 997 | 25 866 |
| Úmrtí celkem | 834 389 | 274 886 | 319 188 |

Maxima nasazení počítají jen přítomné jednotky na území se shodným identifikátorem bitvy v den skutečného střetu. Zahrnují podpůrné jednotky. Přímé zapojení v boji je samostatný součet účastníků aktivních sektorů. Počet různých linií může zahrnovat opakované pokusy v témže regionu. Odchylky závisejí na rozhodování celé koalice.

V hlavním běhu kleslo jednodenní maximum souběhu. Přibylo však 48 dnů s alespoň deseti souběžnými střety a zvýšil se počet využitých směrů. Průměrné pokrytí zásobovacích potřeb Indie v patnáctidenních snímcích do míru, vážené počtem vojáků, bylo 91,4 % a 96,3 %. Ukazatel zahrnuje i přípravu přepravy a případné další mise.

Kontrola záznamů obsazení odhalila v hlavním běhu 95 regionálních dnů bez posádky ve třech mexických regionech. Všechna tři obsazení zanikla po postupném rozpadu kontroly. Ve druhém běhu nastalo 16 dní bez posádky v íránském regionu během již schváleného stahování tureckých sil.

Kontrola součtů úmrtí podle zemí proběhla v měsíčních závěrkách i při míru. Oba rozšířené běhy zahrnovaly dohromady 391 363 kontrol skupin výzbroje. Dvě semena slouží ke kontrole citlivosti. Výsledky nelze vydávat za předpověď obětí skutečného konfliktu.

## Čtvrté kolo kontroly světové války

### Rozhodování koalic a obrana doma

- Každá vláda vyhodnocuje odchod jednou měsíčně. Den vychází ze semene, začátku a identifikátoru války a země. Při kratším měsíci připadne pozdější termín na poslední den měsíce. Výsledek nezávisí na pořadí spojenců ani obnovení uložené hry. Zánik státní moci nebo pravomoci pokračovat se vyhodnocuje každý den. Společný mír dál podléhá hlasování koalice.
- U místního přeshraničního boje může obránce čelit schválenému útoku doma, i když jeho vláda smí pouze pokračovat v obraně. Kontrolují se místní strany, správce regionu, pravomoci obou vlád a přítomnost bojeschopné armády. Tato možnost neplatí při příměří a nedává oprávnění k útoku přes hranici. K samotnému boji nadále musí dorazit jednotky. Porážka ofenzivy může vést k delší přestávce i k ukončení bojů.

### Letecká přeprava

`TransportFleet` používá typ letounu, je-li rozpoznatelný v položce inventáře. Počítá pouze dostupné stroje a zohledňuje výcvik a palivo. Souhrnné záznamy nemají spolehlivou skladbu podle modelů. Po odečtení tankerů z této části inventáře odvozuje simulace podíly podle velikosti, výcviku a schopnosti strategické dopravy. Výpočet nepřidává letadla do inventáře. Následující hodnoty jsou parametry pro kalibraci tříd.

| Třída | Míst | Náklad v tunách | Mez doletu bez tankování v km |
|---|---:|---:|---:|
| Lehká | 22 | 3 | 2 600 |
| Taktická | 64 | 13 | 5 700 |
| Těžká | 106 | 41 | 9 000 |
| Pro rozměrný náklad | 86 | 86 | 10 600 |

Za polovinou doletu klesá využitelná kapacita lineárně až k nule. Tankování může prodloužit dosah dvou nejtěžších tříd. Cestující, vybavení a průběžné zásobování čerpají tutéž přepravní kapacitu. Na dlouhé trase roste spotřeba kapacity podle podílu použitelných strojů. Tato zjednodušená rezervace je konzervativní při souběhu krátkých a dlouhých letů. U starších uložených zpátečních letů bez záznamu spotřebované kapacity zůstává původní přepočet do návratu.

### Kontroly po 90 dnech se semenem 2000

| Konflikt | Dny bojů před a po | Vojenská úmrtí před | Po | Maximum letecky před | Po |
|---|---:|---:|---:|---:|---:|
| Čína a Tchaj-wan | 77 | 8 188 | 8 188 | 0 | 0 |
| Rusko a Ukrajina | 81 | 11 324 | 11 328 | 45 035 | 45 049 |
| KLDR a USA | 14 | 620 | 598 | 107 572 | 100 045 |

Mezikrok se změnou termínů a obranných mandátů ještě bez úpravy letectva zachoval uvedené kontrolní hodnoty. U letectva ukazuje rozdíl mezi krátkým a dálkovým letem například Indie. Na počátku hry má teoreticky 7 111 míst pro krátký let, 4 683 na 3 000 km a 282 na 6 500 km. Skutečné nasazení dál omezují letiště, obrat letadel a zásoby.

### Opakování v plném světě

Čtyři běhy sledovaly 198 zemí v 1 096 denních krocích od 1. ledna 2000 do 1. ledna 2003. Pro každý počet účastníků a každé semeno je výchozí koalice stejná jako ve třetím kole. V rozšířeném zadání zaútočily Rusko, Čína, KLDR, Indie, Brazílie, Írán, Mexiko, Egypt a Jihoafrická republika. Na straně obránců začaly USA, Polsko, Jižní Korea, Japonsko, Austrálie a Argentina. Další členství se řídilo vývojem hry.

| Ukazatel | 2000 před | 2000 po | 42 před | 42 po |
|---|---:|---:|---:|---:|
| Zemí za celou válku | 29 | 29 | 31 | 31 |
| Datum míru | 2. 6. 2001 | 30. 6. 2001 | 14. 4. 2001 | 21. 4. 2001 |
| Poslední pozemní boj | 16. 4. 2001 | 17. 5. 2001 | 28. 2. 2001 | 28. 2. 2001 |
| Dnů s pozemními boji | 438 | 469 | 363 | 363 |
| Maximum souběžných bojů | 20 | 20 | 25 | 24 |
| Součet dní bojů přes všechny linie | 5 502 | 5 670 | 5 187 | 5 870 |
| Samostatných odchodů | 23 | 24 | 19 | 15 |
| Dnů s odchodem | 9 | 23 | 7 | 13 |
| Nejvíce odchodů ve stejný den | 6 | 2 | 5 | 2 |
| Indie na aktivní linii letecky, maximum | 39 511 | 19 257 | 30 855 | 27 551 |
| Vojenská úmrtí | 210 979 | 239 448 | 254 947 | 248 834 |
| Přímá civilní úmrtí | 38 910 | 40 166 | 38 375 | 39 088 |
| Nepřímá úmrtí do konce sledování | 24 997 | 24 802 | 25 866 | 25 324 |
| Celkem | 274 886 | 304 416 | 319 188 | 313 246 |

V obou případech nastal vyjednaný mír. Hra vyhodnotila obranu území USA jako splněnou. Rusko dosáhlo 10,6 % a 44,6 % cíle oslabit protivníka. Jde o výsledek konkrétních běhů. Odchody jsou rozptýlené, shody termínů zůstávají možné. Data odchodů v mandátech souhlasí s členstvím ve všech osmi porovnávaných bězích. Ve dvou nových rozšířených bězích proběhlo 418 378 kontrol skupin výzbroje.

V kontrolách s devíti úvodními účastníky pokračovaly pozemní střety do 13. dubna 2001 v obou bězích. Pro semeno 2000 skončily původně 16. prosince 2000. Místo 154 dní mezi posledním střetem a mírem jich uplynulo 50. Oba nové běhy zaznamenaly regionální příměří 14. dubna u Murmansku. Ve 13 a 15 samostatných odchodech se neopakovalo žádné datum v rámci jednoho běhu.

V rozšířené variantě se semenem 2000 čekal francouzský kontingent od 16. listopadu do 3. prosince 2000 na politické oprávnění v brazilském regionu BR-AP. Šlo o okupované území. Domácí obrana se zde neuplatnila. U semene 42 trvalo 32 dní, než se rozpadla kontrola nad mexickým regionem MX-BCS bez posádky. Parametry této lhůty se v tomto kole neměnily.

## Zámořské posily, místní letecké střety a územní cíle

Při výhradně zámořské ofenzivě se vycvičené zálohy řadí k domácímu uzlu, přes který už na místo dorazilo nejvíce vojáků. Uzel musí zůstat pod domácí kontrolou, mimo bojiště a nárazníková pásma. Jinak se uplatní běžný výběr podle populace a dostupnosti fronty. Další vlny mohou u vycvičených záloh uvolnit až dvě pětiny zbývajícího útvaru. Stále platí domácí rezerva, strop nasazení, kapacita cesty i zásobování.

Pochod do přístavu nezabírá molo. Plánovač může využít loď, která se stihne vrátit před příchodem další kolony. Při zahájení nakládky znovu ověří flotilu a rozpracované nakládky u téhož terminálu. Odjezd i náklad nadále spotřebují skutečnou přepravní kapacitu.

Místní střet stíhaček vyžaduje na obou stranách dostupnou základnu v bojovém dosahu, připravené letouny, personál a volné lety. Obě skupiny se určují před přidělením ztrát. Počet vystavených letounů závisí i na velikosti protější skupiny. Výchozí riziko 1,2 % na vystavený let upravuje tempo a poměr techniky a připravenosti. Jde o kalibrační parametr modelu. Náletové mise mají vlastní evidenci a čerpají ze stejné zásoby letů.

První řádný přezkum územního cíle následuje za 30 až 42 dní, další za 24 až 36 dní. Termín závisí na semeni světa, konfliktu a minulém přezkumu. Splnění cíle, ústup od něj a podpis míru zůstávají samostatnými rozhodnutími. Kapitulace se zohledňuje ihned.

### Zátěžová zkouška ve World 2000

K 1. lednu 2000 vyhlašuje 197 zemí samostatně válku USA. Každá nárokuje americký region dostupný přes pozemní hranici, jinak pobřežní region. Z přípustných regionů se vybírá nejbližší k nejlidnatějšímu domácímu regionu. Nastavení odstraňuje počáteční automatické spojence a nastavuje prioritu cíle na 75. Další kroky provádí běžná simulace. Za zámořské síly se pro účely měření počítají útočníci mimo Kanadu a Mexiko. Počítají se i americká zámořská území. Vojáci na cestě se do přítomných nezapočítávají.

| Semeno | Zámořští vojáci v den 90 před úpravou | Po úpravě | Z nich záložníci před úpravou | Po úpravě | Ztracená letadla USA před úpravou | Po úpravě |
|---|---:|---:|---:|---:|---:|---:|
| 100 | 18 502 | 26 187 | 0 | 5 197 | 216 | 7 |
| 110 | 35 100 | 48 655 | 0 | 13 771 | 209 | 11 |
| 120 | 21 839 | 29 874 | 0 | 5 611 | 207 | 8 |

V prodlouženém běhu se semenem 100 mělo 29. června 2000 na americkém území vojáky pět zemí. Ze 113 683 přítomných bylo 30 376 záložníků. Zámořské státy měly na místě 41 570 vojáků včetně 15 778 záložníků. Před úpravou měly 13 710 vojáků včetně 24 záložníků. Součet počtů přítomných zámořských vojáků přes všechny dny vzrostl z 3 671 896 na 5 112 405.

Od původního cíle ustoupilo 182 zemí v 63 různých dnech, nejvíce sedm za den. Dříve to bylo 188 zemí ve dvou dnech s denním maximem 109. USA ztratily 17 letadel a útočníci 70, dříve 445 a 81. Ze základen v Kalifornii původně zmizelo 436 letadel, po změně v tomto běhu žádné. Vojenská úmrtí dosáhla 42 146, z toho 12 782 na straně USA. Civilních úmrtí bylo 8 846. U všech denních záznamů souhlasí součet padlých s evidencí účastníků.

Na konci probíhalo sedm pozemních střetů. Z 195 formálně otevřených válek bylo 141 stále bez prvního kontaktu. Sledování končí před další týdenní kontrolou neprovedených mandátů po 180 dnech. Zkouška ověřuje chování při souběhu nároků a přepravních omezeních. Pro absolutní počty obětí v takové válce neexistuje přímé historické srovnání.

## Neproveditelné výpravy a spolupráce samostatných útočníků

Následující přehled popisuje rozhodnutí od vyhlášení po ukončení výpravy v plném světě. Vztahuje se na libovolné účastníky. Časy jsou parametry modelu. Požadovaný počet válek, dobytých oblastí ani obětí není vstupem rozhodování.

### Rozhodování vlády

1. Před běžným vyhlášením zvažuje vláda proveditelnost cíle. Přímé zadání války ve scénáři zůstává možné.
2. Vyhodnocuje pozemní hranici, oprávněné rozmístění a námořní přepravu.
3. Porovnává připravenost, sílu obránce a podporu vyplývající ze smluv. Smlouva sama nezaručuje vstup spojence.
4. Promítá do rozhodnutí dluh, palivo a dostupnost zásob.
5. Uplatňuje politickou podporu, soutěživost režimu a nejistotu zpravodajského hodnocení.
6. Vede samostatný záznam průběhu operace u každé války. Starší historie může být bez tohoto záznamu.
7. Sleduje dobu od skutečného postupu. Samotné vydání rozkazu ani čekající útvar ji nevynuluje.
8. Při dlouhé nečinnosti snižuje podporu s ohledem na rozsah mobilizace.
9. Rozlišuje chybějící spojení, frontu na přepravu a existující trasu. Základní trpělivost činí postupně 29, 55 a 85 dní.
10. Trpělivost upravuje podle nákladů, připravenosti, politiky, radikalizace a stálého náhodného výběru pro konkrétní válku. Výsledek se pohybuje mezi 14 a 180 dny.

### Doprava a nasazení

11. U přepravy eviduje vydání rozkazu a poslední skutečný postup.
12. Zohledňuje přiblížení k terminálu, nakládku, zkrácení zbývající cesty a vykládku. Zpáteční plavba nepředstavuje postup útoku.
13. Při vyhodnocení počítá také postup spojenců, nasazení u protivníka a kontrolu cíle.
14. U dlouho nečinných výprav vyhodnocuje průchodnost ve čtrnáctidenních intervalech. Počet přezkumů neudává počet změněných tras.
15. Uvolní neproveditelný rozkaz po 14 dnech bez naložení nebo 28 dnech bez postupu po zahájení nakládky. Dokončené a vracející se transporty mají vlastní pravidla.
16. Při uváznutí upřednostní jinou dostupnou kombinaci cílového terminálu a navazující cesty.
17. Ověřuje souhlas tranzitních zemí i na cestě k předsunutému uzlu. Přístup k přístavu sám neposkytuje průchod do dalšího státu.
18. Při hledání pozemní cesty k odjezdu vylučuje námořní úseky. Důkaz o neprůchodnosti sdílí jen pro stejný cíl a podmínky daného dne.
19. Rozhodnutí o průchodu se v rámci dne sdílí podle hostitele, žadatele a případné bitvy. Návrat a prodlužování existujících oprávnění se posuzují zvlášť.
20. Protiútok doma mění prioritu obrany. Po prvním střetu sám o sobě neruší nasazení na všech zahraničních frontách.

### Spolupráce

21. Od 14. dne mohou státy se společným protivníkem sjednat omezenou operační dohodu. Jednají prvního a patnáctého v měsíci.
22. Při výběru partnera hodnotí vzájemné vztahy, smlouvy, mandát vlády a shodu zájmů. Vzájemní protivníci se nemohou párovat.
23. Dohoda zachovává samostatné cíle a možnost uzavřít mír bez souhlasu druhého státu. Každý stát má současně nanejvýš jednoho takového partnera.
24. Rozděluje role vedení, přepravy, dodávek a zpravodajské spolupráce.
25. Rozpoznává soupeření o stejný cíl. Slabší dodavatel může při nízké podpoře a neúspěchu ustoupit od svého nároku.
26. Hledá použitelný partnerský uzel poblíž cíle s ohledem na správu území a nárazníková pásma.
27. Umožňuje sdílet volná přepravní letadla. Spojenec může poskytnout nejvýše pětinu kapacity, jiný smluvní partner desetinu za úhradu.
28. Odečítá poskytnutou kapacitu u provozovatele a eviduje jeho zpáteční rotaci i při zániku dohody.
29. Umožňuje využít čerstvá hlášení partnera a zapojuje spolupráci do výběru dodavatele materiální pomoci.
30. Dodavatel měsíčně převádí půl procenta schváleného měsíčního obranného rozpočtu. Obě strany účtují shodnou částku v přepočtu na společnou měnu.

### Změna strategie a konec výpravy

31. Po vyčerpání trpělivosti může stát s dostupnými silami přesunout prioritu na námořní nebo letecké operace. Dosah a možnost střetu se ověřují při nasazení.
32. Umožňuje přejít k nepřímé podpoře, hospodářskému tlaku nebo obraně. Embargo se uplatní přes pravidla obchodních omezení.
33. U neproveditelného výsadku zastaví další útočné pozemní rozkazy. Drží se možnosti vlastní obrany.
34. Umožňuje zahájit jednání před prvním střetem.
35. Zohledňuje samostatnou dobu pro vyjednávání, politický souhlas a partnerskou dohodu. Po pozastavení útoku mají státy dalších sedm dní na přehodnocení.
36. Ukončení nečinného mandátu chrání probíhající války, původní historické konflikty, obranu napadeného území, boj o přežití i skutečný postup. Dosažená dohoda má vlastní pravidla stabilizace.

### Evidence a rozhraní

37. Přehled konfliktů filtruje fáze, ukazuje četnosti v daném rozsahu a obnovuje filtr po návratu z detailu. Náročné přehledy se sestaví až po rozbalení.
38. Detail uvádí hlavní cíl, strategii, překážku, nečinnost, přezkumy tras, zahájení jednání a pozastavení útoku.
39. U partnerů zobrazuje role, uzel, soupeření a počty dnů podle činnosti. Dny s leteckým či námořním mandátem se nezaměňují za počet provedených úderů. Rozhraní neprozrazuje budoucí rozhodovací lhůty.

### Kontrola kalibrace v plném světě

Výchozí svět z 1. ledna 2000, semeno 100, výchozí parametry a 180 denních kroků. Všechny čtyři konflikty zůstaly v obou verzích otevřené. V posledním scénáři se Čína účastní již od vyhlášení. Frontové dny se sčítají přes souběžná bojiště. Vojenská úmrtí zahrnují všechny účastníky daného konfliktu.

| Scénář | Dny kontaktu před → po | Frontové dny před → po | Vojenská úmrtí před → po |
|---|---:|---:|---:|
| Rusko proti Ukrajině | 178 → 178 | 257 → 258 | 59 243 → 57 775 |
| Čína proti Tchaj-wanu | 174 → 174 | 167 → 167 | 13 128 → 13 128 |
| Indie proti Pákistánu | 175 → 175 | 167 → 179 | 23 961 → 23 970 |
| Rusko s Čínou proti USA | 166 → 164 | 414 → 289 | 18 591 → 18 130 |

U posledního scénáře se počet frontových dnů změnil výrazněji než celková ztráta personálu. První verze změny přitom dávala jen 84 frontových dnů. Při zkoušce 197 nezávislých vyhlášení se ukázalo, že jediný protiútok mohl zavřít všechny zahraniční úkoly. Po opravě bylo v amerických regionech přiřazeno mexickým útvarům 68 551 vojáků ve dni 159 a 72 018 ve dni 160. Při prvním pokusu klesl druhý údaj na nulu. Tuto situaci pokrývá také test se dvěma různými dvojicemi sousedních států.

Po 180 dnech ve zkoušce 197 vyhlášení zůstalo otevřeno 65 válek oproti původním 195. Bez prvního kontaktu jich bylo 12 oproti 141. První kontakt zaznamenalo v obou verzích stejných 55 dvojic. Na území USA se dostaly jednotky 16 států oproti původním 15. V daný den zde bylo 98 450 zahraničních vojáků na úkolu včetně 24 978 záložníků. Kumulativní vojenská úmrtí dosáhla 45 525, z toho 12 497 na straně USA, přímá civilní úmrtí 8 368.

### Dva roky po souběžném vyhlášení

Jeden pokračující běh se stejnými cíli jako u půlročního měření. D0 je stav bezprostředně po vyhlášení. Rok 2000 byl přestupný. Čísla k 365. a 730. dni jsou z 31. prosince 2000 a 31. prosince 2001.

| Stav či součet od začátku | Den 180 | Den 365 | Den 730 |
|---|---:|---:|---:|
| Otevřené konflikty | 65 | 22 | 0 |
| Z nich bez jediného střetu | 12 | 2 | 0 |
| Ukončené bez střetu | 130 | 140 | 142 |
| Útočící vojáci v USA na úkolu | 98 450 | 0 | 0 |
| Vojenská úmrtí USA | 12 497 | 27 184 | 27 190 |
| Ostatní vojenská úmrtí | 33 028 | 62 035 | 62 432 |
| Přímá civilní úmrtí | 8 368 | 9 829 | 9 847 |

V průběhu simulace uzavřelo dohodu o operační spolupráci 104 zemí. Přímý kontakt s protivníkem zaznamenalo 55 z 197 dvojic. Současně probíhalo nejvýše deset pozemních střetů. Nejvyšší počet útočících vojáků na úkolu v amerických regionech byl 108 420. Brazílie kontrolovala Americké Panenské ostrovy 42 dní, Tchaj-wan Guam 33 dní a Nový Zéland Americkou Samou 45 dní. Všechny regiony se vrátily pod správu USA. Poslední pozemní střet byl ve dni 335. V celém světě se nezaznamenalo použití jaderných zbraní.

V den ukončení mělo 121 válek mírovou dohodu a 76 skončilo zánikem mandátu pro nečinnost. Zůstává dlouhé čekání na uzavření některých přijatých mírů. Surinam vstoupil do jednání ve dni 53 a uzavřel mír ve dni 490. Paraguay začala jednat ve dni 56 a uzavřela poslední mír ve dni 644. Ani jedna z těchto dvojic nezaznamenala boj. Po přijetí návrhu se pozastavuje útok a rozhoduje běžný proces ratifikace včetně politického souhlasu. Denní výpis tohoto pokusu neobsahuje jednotlivé hlasy, takže nelze určit, který požadavek zdržel každý z podpisů.

Ve všech 731 snímcích souhlasí vojenská úmrtí s evidencí účastníků každé dvojice a součet úmrtí USA s jejich národní evidencí. Žádná dvojice se během měření znovu neotevřela. Hromadné vyhlášení je zatěžovací zkouška rozhodování a kapacit. Jeden běh neověřuje statistickou pravděpodobnost války nebo očekávanou výši ztrát.

## Společné operace a kontrola deseti scénářů

Pořadí práce vychází ze závislostí mezi výpočty. Čísla odkazují na návrh 70 změn. Příklad s vyhlášením války všemi státy je pouze zátěžová zkouška v nástroji `war-series`. Pravidla simulace platí i pro státy, které během hry teprve vzniknou.

### Výkon a měření (44–51)

- **44–45**. Průchodnost týlu se zjišťuje při hledání cesty od fronty k dostupným letištím a přístavům. Spojenci mohou sdílet výsledek jen při shodě nákladů a oprávnění.
- **46–47**. Uložená cesta se další den kontroluje včetně nákladů odmítnutých alternativ a zdržení při přesunu. Změna obsazení, průchodu, poškození nebo provozu v relevantní oblasti vynutí nový výpočet. Přístup k terminálu a volná kapacita se vždy vyhodnocují znovu.
- **48–50**. Denní přehled sdružuje regiony, terminály, oprávnění, účastníky a jejich armády. V rozsáhlém konfliktu mohou státy sestavovat návrhy ze stejného ranního stavu souběžně. Společný rozpočet, rezervace a pohyb se účtují ve stabilním pořadí.
- **51**. Histogram `worldsim.military.phase` měří milisekundy pro diplomacii, plánování, přidělení sil, přesun, boj, letecké operace a obnovu i uzávěrku. Uzávěrka zahrnuje také přepravu a aktualizaci nosičů. Hodnoty z paralelních běhů obsahují čekání na procesor.

### Kalibrační protokol (62–70)

Po sestavení CLI v režimu Release lze provést celou sérii příkazem

```sh
dotnet build src/WorldSim.Cli -c Release
python3 scripts/war-series.py /tmp/war-current --workers 4 --seeds 100 2000
python3 scripts/war-series.py /tmp/war-current --read --baseline /tmp/war-previous/results.csv
```

- **62–64**. Nástroj porovná rozptyl výsledků pro stejnou sadu semen, nejvyšší denní podíl přidělených pozemních sil na aktivním personálu účastníků, přítomnost na původním území obránce a příčiny omezení na válčištích účastníků.
- **65–66**. Upozornění vyvolá pokles přidělených sil o více než 60 % z alespoň 5 000 během jediného dne v pokračující válce. V souboru `drops.csv` lze odlišit změnu přidělení od úbytku personálu, porovnat denní ztráty a zjistit, zda se zavřela fronta či změnila dostupnost uzlů. Kontrola ověřuje počty záložníků, nezáporné stavy útvarů, dílen, techniky a munice, pokrytí zásob i součet vykázaných vojenských úmrtí.
- **67–68**. Fáze se sčítají v dnech za jednotlivé války. Jednání bez přerušení po 90 dnech se vykazují odděleně. U pokračujícího konfliktu dává důvod čekání na mír detail operace.
- **69–70**. Pro Kargil a Falklandy se používají období z `docs/calibration/war-scale-reference.csv`. Začátek je vždy ve světě roku 2000. Mění se rozsah bojů, síly a mandáty, takže výsledek nemá povinně reprodukovat historické ztráty. Předchozí řada se páruje podle scénáře a semene. Větší změny, růst počtu chyb nebo dlouhých jednání se označí k přezkoumání. Výpočet se při porušení účetní kontroly ukončí chybou.

### Koalice a mír (9–18, 36–43)

- **9–11**. Samostatní útočníci na společného protivníka se mohou dohodnout na společném velení. Vstup vyžaduje souhlas s každým partnerem. Výběr vedení zohledňuje sílu, připravenost, důstojníky i podporu vlády. Úloha vychází z prostředků a závazků člena.
- **12–14**. Přepravní výpomoc, pronajatá letadla, přístup na základny, zásoby, zpravodajství a finanční příspěvky umožňují účast i menším státům. Převody mají stejnou částku u plátce i příjemce. Zapůjčená kapacita se rezervuje u poskytovatele.
- **15–18**. Při překryvu nároků se porovná priorita, slabší nárok může vláda přehodnotit. Spory a dlouhodobý neúspěch snižují ochotu pokračovat. Při odchodu partnera mohou ostatní pokračovat. Sdílené velení samo o sobě nezavazuje ke společnému míru.
- **36–39**. Po neúspěšném hledání cesty může útočník omezit činnost, zahájit jednání a nechat vypršet mandát. Aktivní nasazení, obrana a zděděné konflikty mají zvláštní ochranu. Nový bezkrevný spor bez boje či okupace může projít zkrácenou kontrolou dohody. Evidence rozlišuje čekání na souhlas státu, koalice nebo frakcí a sledování klidu zbraní.
- **40–43**. Po přijetí návrhu se zohlední trvání klidu a předchozí kola jednání. Pozastavení boje, zamrzlý spor a uzavřený mír mají odlišné účinky. Počet signatářů, vojenská aktivita a neshody mění délku ověřování. Neúspěch může stát vládu podporu a zvýšit investiční riziko.

### Zásobování, velení a pozemní boj (27–35, 1–8, 19–26)

- **27–30**. Přístupová cesta může vést přes více států s průchodem. Pozemní úseky využívají silniční a železniční síť. Následuje letecká nebo námořní přeprava a cesta z překladiště k frontě. Nedokončená nakládka drží část kapacity přes půlnoc. Změna uzlu na cestě vyžaduje dostupný cíl a čas na odklon včetně případného samostatného nákladu.
- **31–35**. Civilní lodě zohledňují rozpočet, dostupné obchodní loďstvo a přetížení. Osoby, nákladní místa a zásoby se evidují odděleně. Opravy poškozených terminálů a pozemních spojení zpomalují chybějící součástky a zatížená přeprava.
- **1–4**. Velitelství pracuje v cyklech přibližně 75 až 120 dní. K předčasné revizi může vést ohrožení jiné fronty nebo trvalý výpadek zásobování. Posuzuje se dosažitelnost hlavního i vedlejšího cíle, délka neúspěchu a změna skutečného postupu.
- **5–8**. Obrana má přednost při ohrožení vlastního území. Příprava, přesun, střet, upevnění pozic, přeskupení či stažení vycházejí ze stavu operace. Kvalita štábu, výcvik a slábnoucí zkušenost z minulých válek ovlivňují volbu hlavního směru.
- **19–22**. Při dostatečné šířce a obsazení se linie může rozdělit na jemnější úseky se zachováním lidí, podílů kontroly a izolace. Další frontu omezuje přístup, personál a zásobování. Rozdělení národního rozpočtu mezi souběžné směry zohledňuje předchozí nasazení i naléhavost.
- **23–26**. Stahování zohledňuje únavu a průchodnost návratu. Prodloužené zásobování přes obsazené území potřebuje ochranu týlu. Šířka linie ovlivňuje potřebné síly, počet využitelných os i rozlišení intenzivního střetu, pozičního boje a držení pozic.

### Přehled konfliktů (52–61)

- **52–55**. Seznam zahrnuje také partnery, seskupuje samostatné války podle společného protivníka a rozlišuje pomoc, nasazení a čekání na dopravu. Využití přepravy je národní údaj. Při součtu přes různé války by se opakovalo.
- **56–58**. Detail obsahuje události a měsíční grafy ztrát a nejvyššího nasazení. Přepínač na mapě zobrazí schematické spojnice uzlů aktuální přepravy. Čára vyjadřuje propojení regionů, přesná dráha plavidla ani letový plán se nezobrazují.
- **59–61**. Detail ukazuje doložené překážky postupu, stav schvalování míru a po ukončení hodnocení splnění hlavního cíle každého účastníka se zaznamenaným mandátem.

### Kalibrace po úpravách

Výchozí stav je 1. ledna 2000, den nula. Délka pokusu zahrnuje i období po dohodě. V každém scénáři se hodnotí pouze vybrané konflikty v souběžně běžícím světě. Jedno vyhlášení může vést ke vstupu dalších zemí včetně tehdejších členů obranných paktů. Rozšířená světová válka začíná s Ruskem, Čínou, KLDR, Indií, Brazílií, Íránem, Mexikem, Egyptem a JAR proti USA, Polsku, Jižní Koreji, Japonsku, Austrálii a Argentině. Hromadný scénář naopak zahajuje 197 samostatných sporů s územními cíli proti USA.

Každá dvojice čísel uvádí výsledek pro semeno 100 a poté 2000. Úmrtí zahrnují všechny účastníky zkoumané války. Den uzavření znamená konec posledního otevřeného sporu bez ohledu na způsob ukončení. Počet front vyžaduje oboustranný pozemní boj.

| Scénář | Dní | Den uzavření | Dní se střetem | Nejvíc souběžných front | Vojenská úmrtí | Civilní úmrtí |
|---|---:|---|---|---|---:|---:|
| Itálie proti Vatikánu | 30 | 21 / 21 | 4 / 5 | 1 / 1 | 0 / 0 | 0 / 0 |
| Fidži proti Česku | 365 | 98 / 98 | 0 / 0 | 0 / 0 | 0 / 0 | 0 / 0 |
| Indie proti Pákistánu | 365 | 280 / 343 | 238 / 250 | 4 / 4 | 63 591 / 72 096 | 3 141 / 3 578 |
| Rusko proti Ukrajině | 730 | 266 / 308 | 239 / 166 | 2 / 2 | 68 904 / 53 395 | 2 824 / 2 991 |
| Čína proti Tchaj-wanu | 365 | oba otevřené | 359 / 356 | 1 / 1 | 23 505 / 25 273 | 6 154 / 6 430 |
| Argentina proti Británii o Falklandy | 365 | oba otevřené | 353 / 82 | 1 / 1 | 3 201 / 882 | 4 / 1 |
| Rusko proti Polsku a spojencům | 365 | oba otevřené | 213 / 364 | 2 / 3 | 14 294 / 80 033 | 3 277 / 4 281 |
| Rusko a Čína proti USA | 730 | 504 / 525 | 431 / 435 | 3 / 4 | 51 331 / 59 079 | 18 829 / 17 062 |
| Rozšířená světová válka | 730 | 490 / 518 | 438 / 478 | 17 / 24 | 199 813 / 217 284 | 53 825 / 57 626 |
| 197 vyhlášení proti USA | 730 | 553 / 630 | 420 / 434 | 10 / 11 | 79 886 / 78 330 | 9 817 / 10 114 |

V prvním průchodu u obou semen zůstala po 730 dnech jedna zamrzlá výprava bez střetu. Zjištěnou příčinou bylo zastavení revize mandátu při automatickém přechodu do zamrzlého stavu po 180 dnech klidu. Po opravě a novém výpočtu obou hromadných scénářů nezůstala od 231. a 266. dne žádná otevřená válka bez kontaktu. V původní verzi se semenem 100 nastal tento stav až ve dni 644. Pravidlo ponechává možnost zamrznutí po skutečném boji. V druhém běhu o Falklandy takový stav na konci roku opravdu nastal.

Ve 20 pokusech a 9 550 denních krocích neohlásily účetní kontroly chybu. Pokles přidělených sil překročil práh v 74 případech. U 49 současně ubylo aktivních front. Tři nejasné změny z 58. a 74. dne zkoušky Rusko–Polsko byly prověřeny opakováním se záznamem změn úkolů. Původní útvary byly na návratové cestě nebo v domovském regionu. Odhlášení ze seznamu přidělených sil proto nelze přičíst padlým.

Výsledky jsou citlivé na vývoj front. U Polska se mezi semeny lišil počet dnů se střetem o 151 a součet dnů jednotlivých pozemních front se změnil z 208 na 656. U Ruska a Číny proti USA dosáhla první výprava nejvýše 36 457 vojáků na původním americkém území. Ve druhém běhu se tam přítomnost pozemních sil útočníka nepotvrdila. Historické srovnání v prvních 71 dnech Indie a Pákistánu vychází na 3 467 a 1 369 vojenských úmrtí oproti 1 172 v Kargilu. V prvních 83 dnech u Falkland je to 591 a 32 oproti 1 001 v historické válce. Široký rozsah výsledků dvou semen nepostačuje k odhadu pravděpodobnosti ani k univerzálnímu nastavení koeficientu ztrát.
