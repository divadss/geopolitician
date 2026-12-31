# Změny statistik za kredity ve World 2000

Tlačítkem **±** u hlavních ukazatelů nebo v tabulce diplomatických vztahů upravíš hodnotu přímo na místě. Každé **+** nebo **−** posune návrh o změnu za 100 kreditů podle aktuálního ceníku daného území. Opačným krokem poslední posun vrátíš. Můžeš také přepsat číslo a zkontrolovat výsledek po zaokrouhlení ceny na celé kredity. Zaměstnanost zadávej v procentech. Kredity se odečtou až po potvrzení. Tlačítko **Zrušit** nebo klávesa **Esc** návrh zahodí.

V panelu země rozbal **Změnit za kredity** pod záložkami. Nabídka se mění podle tématu. Například v ekonomice najdeš ceny bydlení, nájemné, volná místa i rekvalifikace. Tlačítka **±** u dalších hodnot otevřou stejný formulář s předvoleným ukazatelem a případně stranou, partnerem, spojem nebo přístavem. V záhlaví panelu zůstává úplný katalog a historie.

Zkontroluj území. U regionálních ukazatelů můžeš přepnout z vybraného regionu na celou zemi. Celostátní změny platí pro celou zemi i při otevření z regionu. Zvol směr a částku, případně zadej velikost změny. Jakmile se zobrazí náhled, můžeš zadat i cílovou hodnotu. Před potvrzením zkontroluj dosažitelný výsledek po zaokrouhlení a zbývající kredity.

- **100 kreditů** se připíše při první přihlášené návštěvě každého dne v pásmu Europe/Prague. Ušetřené kredity zůstávají na účtu.
- Každá platba účinkuje ihned. Není potřeba vybrat cílovou částku. Počet zásahů ani denní útrata nemají vlastní strop. Rozhoduje zůstatek, rozsah ukazatele a dostupnost cíle.
- Hráči upravují stejný svět. Mezi náhledem a potvrzením se může stav změnit. Server znovu vypočítá dopad na aktuální stav. Nová verze ceníku, jiná větev, neplatný rozsah nebo změna důsledku pro vyhlášení války vyžadují nový náhled.
- Hru může pozastavit nebo spustit jen administrátor. V pauze si přes **±** můžeš připravit změnu a zkontrolovat její dopad. Potvrdit ji můžeš až po spuštění hry. Archiv je pouze ke čtení.
- **Historie země** uvádí veřejné dopady do revize vybraného snímku. Nákup na Nový rok po vzniku snímku proto uvidíš až v živém pohledu nebo v pozdějším archivu. **Moje útraty** obsahují vlastní účtenky přihlášeného hráče a zobrazují se jen v živém pohledu. Administrátor vidí útraty jednotlivých hráčů ve [správě účtů](ACCOUNTS.md#přehled-účtů-a-útrat). V grafech jsou označeny měsíce spadající do posledních 50 zásahů v dané zemi. Publikované měsíční řady se zpětně nepřepisují.

[Hráčské státy](PLAYER-STATES.md) jsou před přímými zásahy za kredity chráněné. Ochrana platí i pro zakladatele, později připojená území, obě strany diplomatického zásahu, společnou měnu a dotčené dopravní linky. Během přípravy se kontroluje i rezervované území a původní země.

Základní úrokovou sazbu lze změnit tam, kde o ní země rozhoduje samostatně. Samotný pevný kurz tomu nebrání. U neodvolatelně převedených měnových jednotek určuje sazbu společná autorita. Původní přepočet účetních částek dál platí. Po přijetí společné měny nebo při používání cizích bankovek nelze sazbu přepsat pouze pro jednu zemi. Rozhodnutí vydavatele měny se zároveň projeví i u dalších uživatelů stejných bankovek. Pokud by tím došlo k zásahu do sazby chráněného státu, změna za kredity se neprovede.

## Výchozí ceny

| Cíl | Výsledek |
|---|---|
| Mínění státu A o B | 100 kreditů za jeden bod oběma směry. Mínění B o A zůstává stejné. |
| HDP nebo populace | 100 kreditů přidá přibližně 0,00953 %. Za 100 000 kreditů hodnota vzroste o 10 %. |
| HDP na obyvatele | Za 100 000 kreditů vzroste výkon ekonomiky i HDP na obyvatele o 10 %. Počet obyvatel a věková struktura se nemění. |
| Podpora vlády | 100 kreditů přidá nebo odebere 0,1 bodu. |
| Podpora strany | 100 kreditů změní podporu o 0,05 bodu. Podíly ostatních stran se přepočítají poměrně. |

Pro procentní změny je násobek `1,1 ^ (směr × kredity / (10 × základní cena × podíl))`. Opačný směr hodnotu dělí stejným násobkem. Bez mezilehlého vývoje světa má jedenáct jednotlivých nákupů za 100 stejný účinek jako jeden za 1 100. Při přímé změně počtu obyvatel nebo hustoty se počet lidí zaokrouhluje. Zlomky osob zůstávají v samostatné evidenci a vstupují do další změny. Přírůstek z plateb je oddělený od porodů, úmrtí a migrace.

U bodů a procentních bodů je změna `směr × kredity / (základní cena × podíl)`. Celá země má podíl 1. Region používá výchozí podíl obyvatelstva v aktuálním účetním území, u HDP, HDP na obyvatele a produktivity podíl výchozího výkonu. Aby malé regiony nešlo jediným přídělem několikanásobně zvětšit, cena za jeden bod nebo desetinu kroku +10 % neklesne pod 100 kreditů, případně pod nižší cenu zvolenou administrátorem pro celou zemi. Úprava údaje sama sobě nezmění cenu. U mínění s desetinným zbytkem lze poslední zlomek kroku zaplatit za nejbližší vyšší celý kredit. Vyšší přeplatek se odmítne.

Při dosažení −100 začne diplomatická krize mezi státy A a B, pokud už spolu neválčí. U placené změny je nutné potvrdit riziko války. Při trvající hodnotě −100 rozhodne vláda za 2 až 5 herních dnů. K válce je třeba i nepřátelství protistrany, závažný incident nebo vyhrocený spor. Vláda musí mít pravomoc, politickou podporu a prostředky na tažení. Aktivní obranný závazek mezi zeměmi, probíhající ultimátum či čerstvě přijaté ústupky vyhlášení blokují. Hra při ukončení krize uvede důvod. Zlepšení mínění před rozhodnutím krizi ukončí. Opačný směr se posuzuje zvlášť. Načtení uloženého světa lhůtu neobnovuje. Platí i pro státy bez společné hranice. Simulace jim nevytvoří smyšlenou pozemní hranici. Pohyb vojsk zůstává autonomní.

U konfliktu bez fronty se každý den bez bojů započítá do doby klidu. Po 90 takových dnech mohou obě fungující vlády při týdenním vyhodnocení uzavřít mír i bez jediné bitvy. V diplomacii se zobrazuje fáze konfliktu, počet dní bez bojů a počet kol jednání. Přítomnost obou námořnictev ve stejném námořním sektoru se eviduje zvlášť. Sama o sobě nezpůsobí ztráty ani změnu území.

Dokud mezi státy bez fronty nedošlo k boji, přispívá jejich konflikt k nejistotě investorů v obou zemích stejnou měrou. Cílové snížení plánovaných investic z tohoto důvodu je nejvýše 5 % a s každým klidným dnem klesá až k nule po 90 dnech. Simulace dopad vyhlazuje při měsíční uzávěrce. Jde o herní odhad. Další krize mohou každou zemi ovlivnit jinak.

## Dostupné statistiky

[Katalog simulace](../src/WorldSim.Simulation/InterventionMarket.cs) obsahuje 77 ukazatelů. U 39 lze určit region. Dostupnost závisí na zemi a datu. Některé účty jsou k dispozici až po první měsíční uzávěrce. Procentní změna nulového základu, změna měnové sazby u sdílené měny a zásah do společného cla jedním členem se odmítnou bez platby.

| Záložka | Nový zásah | Výchozí kladný krok za 100 kreditů v celé zemi |
|---|---|---|
| Přehled a obyvatelstvo | Limit přijetí migrantů a atraktivita pro stěhování | Limit × 1,00478 nebo atraktivita +0,2 procentního bodu |
| Ekonomika | Tempo výstavby bytů, rekvalifikace, přirážka k úroku nových úvěrů | Výstavba × 1,00478, rekvalifikace × 1,00958 nebo přirážka +0,05 procentního bodu |
| Školství a zdravotnictví | Fyzická kapacita při zápisu nebo úvazky ve zdravotnictví | × 1,00478 |
| Cestovní ruch a doprava | Nabídka lůžkonocí nebo počet míst na konkrétním odchozím spoji | × 1,00958, místa se zaokrouhlují na celé číslo |
| Terminály a jídlo | Překládka jídla ve vybraném přístavu | × 1,00958 |
| Energie | Přenosová kapacita sítě | × 1,00478 |
| Politika | Podíl aktivních členů vybrané strany | +0,2 procentního bodu při zachování počtu členů |

Uvedené násobky jsou zaokrouhlené. Nová pravidla se ukládají do světa. Přijetí migrantů, výstavba, zápisy a využití dopravy dál závisí na poptávce a ostatních omezeních. Násobek překládky nemění zásoby jídla. Sazby dříve sjednaných půjček zůstávají stejné. Pokud se po zaokrouhlení počet míst nebo aktivních členů nezmění, nákup se neprovede.

Změny stavů a souvisejících aktuálních ukazatelů jsou okamžité. Při změně HDP se upraví nominální i reálný výkon, při změně populace také věkové skupiny, pracovní síla a údaje na obyvatele. Změny sazeb a násobků se projeví v příslušném toku při jeho běžném výpočtu. Například změna porodnosti dnes neupraví již narozené děti. Aktuální hodnoty dál podléhají vývoji simulace.

Změna počtu volných míst se při měsíční uzávěrce promítne do cílové poptávky firem po práci v průmyslu a službách. Nábor omezují dostupní pracovníci a rychlost, s níž podniky upravují stavy. Zbývající vliv zásahu se každou uzávěrkou zmenší na polovinu. Jde o herní odhad. Při změně obyvatelstva regionu se pracovní síla a zaměstnanost celé země přepočtou podle aktuálních údajů jednotlivých regionů.

### Co se stane při další uzávěrce

- Při změně zaměstnanosti se přesun mezi pracujícími a nezaměstnanými rozdělí do odvětví. Počty vojáků ve službě se tím nemění. Příští výpočet mezd a daní vychází z upraveného zaměstnání. Smluvené mzdy a již odpracované hodiny v uzavřeném měsíci zůstávají v historii.
- Přímý zásah do pokrytí zdravotní péčí či výukou upraví využití dostupných kapacit. Sám nepřidá pracovní úvazky ani peníze. Při uzávěrce péče nebo zápisu žáků se změna v procentních bodech vztahuje k počtu potřebných ošetření nebo míst. Zaokrouhlí se až společný výsledek po zohlednění peněz, personálu a prostor. Kladné i záporné zlomky se přenesou do dalšího období. To je důležité hlavně pro malé regiony, kde by i nepatrné zhoršení mohlo jinak ubrat celé místo. Změna efektivity sama nejvýše zdvojnásobí dostupnou kapacitu a neobnoví zavřené pracoviště. Počet školních míst a zdravotnického personálu lze měnit i samostatně.
- Změna podpory strany zachová součet volebních podílů, přepočítá regiony, průzkumy a váhy pro příští hlasování. Dlouhodobé základny stran nemusejí pokrývat celý elektorát. Jejich součet se zachovává zvlášť. Změna loajality se promítá do mocenských skupin, politická soutěž do skutečné praxe institucí. Samotný zásah nepřepisuje ústavu.
- U životní úrovně, přitažlivosti pro stěhování, vodního stresu, stability a tlaku na reformy se jednorázová odchylka při dalších uzávěrkách postupně tlumí. Zbývající vliv klesá na polovinu za šest měsíců. Hra dál vyhodnocuje nové podmínky, přímá změna vodního stresu sama nemění množství podzemní vody.

## Správa a vyúčtování

Ve World 2000 jsou zásahy ve výchozím stavu zapnuté. V záložce **Správa** může administrátor zásahy vypnout nebo změnit základní cenu vybraného ukazatele. Každé uložení zvýší verzi pravidel. Ceny jsou herní nastavení. Nejde o historické odhady.

Rozhraní používá adresu `/api/v1/worlds/world-2000/interventions`. Veřejné je pouze čtení historie země. Zápisy vyžadují přihlášení a CSRF token.

| Metoda a cesta | Účel |
|---|---|
| GET `?country=CZE` | Větev, verze pravidel, katalog, strany, partneři a dostupné spoje a přístavy v `targets`. Parametr `region` doplní místní ceny. |
| POST `/preview` | Výpočet bez zápisu a bez rezervace |
| POST na základní adresu | Potvrzení s identifikátorem požadavku, větví a verzí pravidel |
| GET `/receipt/{request}` | Ověření jedné vlastní žádosti bez účtování |
| GET `/mine?offset=0` | Vlastní účtenky po 50 položkách |
| GET `/history?country=CZE&offset=0` | Anonymní události vybrané větve, volitelně s datem archivu |
| POST `/policy` | Změna nastavení administrátorem |

Server určí účet z relace. Zámek světa řadí požadavky společně s během simulace. SQLite v jedné transakci ověří verzi a dostatek kreditů a zapíše útratu, veřejnou událost, stav světa i obnovovací kopii. Klíčem je dvojice účtu a identifikátoru požadavku. Před potvrzením uloží prohlížeč požadavek pod účtem a světem. Pokud se odpověď ztratí, při příštím otevření změn ve stejném prohlížeči se nejdřív ověří účtenka. Samotné ověření nespouští nový nákup. Pokud účtenka chybí, lze na výslovný pokyn zopakovat původní žádost. Stejný klíč s jiným obsahem server odmítne. Pokud již běží příprava dalšího dne, hra přijme žádost do fronty a částku rezervuje. Při zpracování na začátku následujícího dne znovu ověří oprávnění, cenu a případné potvrzení rizika války. Platba a účtenka se uloží společně se změnou světa. Při zamítnutí se rezervace automaticky uvolní. Opakování téhož požadavku vrací uložený výsledek.
