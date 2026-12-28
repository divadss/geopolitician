# Vlastní stát ve World 2000

Po přihlášení otevři **Účet → Můj stát**. Začít můžeš také z detailu regionu na mapě. V přehledu můžeš porovnávat i území dražší než tvůj zůstatek. Ve hře během pauzy můžeš volby připravit. Založení potvrdíš v běžícím světě.

## Průvodce založením

1. **Území.** Vyber zemi a region. Náhled přepneš mezi okolím a celou zemí. Připnutý region zůstane pro porovnání při dalším hledání.
2. **Osamostatnění.** Zvaž cenu, možnosti místní správy, zásobování a reakci původní vlády. U nedostupné cesty je uveden důvod.
3. **Vláda.** Vyber ústavu. Získáš jednu vedoucí funkci. Srovnání rozlišuje přímé rozhodování, nutný souhlas, předkládání návrhů, vyjednávání a chybějící pravomoc.
4. **Zakládací listina.** Zadej jméno a vytvoř vlajku. Podrobnější volby upravují fungování parlamentu, nástupnictví, správu, hospodářství, měnu, zahraniční orientaci a pověření vlády.
5. **Potvrzení.** Zkontroluj tři složky ceny, zůstatek po rezervaci, první funkci a podmínky předání. Potvrzením se rezervují kredity i území. V časové ose následují příčina odtržení, jednání o předání moci a výsledek.

Při výběru i těsně před rezervací server kontroluje původní stát, aktuální správu, okupaci, spory a rezervace. Nelze založit stát v regionu, který už ovládá jiný hráč, ani koupit odtržení z hráčského státu. Původní zemi musí zůstat alespoň jeden region. Obě části potřebují nejméně 10 000 obyvatel. V jedné původní zemi může probíhat jen jedno placené odtržení najednou. Po úspěchu následuje roční lhůta.

Nezávislost vzniká druhého dne měsíce po uzávěrce, nejdříve osm dnů od potvrzení. I při nejdelším čekání se vejde do **40 herních dnů**. Datum se řídí herním kalendářem. Odhlášení přípravu nepřerušuje. Pokud například území mezitím převzal jiný hráč nebo už nezůstala životaschopná původní správa, rezervace se zruší. Účet získá zpět disponibilní kredity i možnost založení.

Úspěšným vznikem se platba zaúčtuje právě jednou. Jeden účet může za celou dobu založit **jediný stát**. Změna vlády, smrt postavy, ztráta území ani začátek nové větve nárok neobnoví. Běžné politické, vojenské a hospodářské vztahy pokračují. Založený stát se může rozšířit i přijít o území.

## Jak číst cenu

Server používá výchozí podmínky scénáře. Pozdější inflace, poškození regionu ani přímý zásah za kredity nezlevní nákup. Vývoj světa může změnit přípustnost cesty, režim původní vlády a podmínky předání.

| Složka | Výpočet |
|---|---|
| Region | Výkon, obyvatelstvo a plocha vůči referenčnímu regionu. Další vlivy upravují základ v rozmezí −25 až +45 %. Minimum je 250 kreditů. |
| Cesta | Samostatně zaokrouhlené procento z ceny regionu. Referendum má nulovou přirážku, vojenský převrat 30 %. |
| Forma vlády | Shodné uspořádání je bez příplatku. U změny se porovnává politická soutěž, občanské svobody, kontrola moci, pravomoci hlavy státu a pravidla nástupnictví. |

Každá položka se zaokrouhluje na 25 kreditů. Označme poměr k referenční hodnotě jako `x` pro roční výkon, `p` pro populaci a `a` pro rozlohu. Základ před úpravami je `550 × x^0,4 + 350 × p^0,4 + 200 × √a / (1 + √a)`. V Praze mají všechny tři poměry hodnotu jedna. Výsledkem je **1 000 kreditů**. Při převratu stojí cesta dalších 300 kreditů a případná změna ústavy se přičte zvlášť.

Model využívá 45 vstupů. Rozlišuje pobřeží a skutečně dostupný přístav, dopravní spojení, výrobu, služby, zásobování, půdu a správní význam. Náročnost udržení státu se zobrazuje zvlášť. U vnitrozemského města může o zásobování rozhodovat jediný soused.

## Cesty a pravomoci

Dvanáct cest zahrnuje referendum, jednostranné vyhlášení, dohodu s vládou, rozpad federace, finanční vyrovnání, dekolonizaci, mediaci, záruku mocnosti, mírovou konferenci, vojenský převrat, povstání a rozpad centrální moci. Při převratu mohou přejít místní vojáci. Odečtou se původnímu státu. Válka závisí také na legitimním mandátu k nasazení, silách a přístupu k území.

Šestnáct forem vlády zahrnuje šest monarchií. V parlamentní monarchii vedeš vládu jako premiér. V dualistické, absolutní, volební nebo dynastické monarchii rozhoduješ jako panovník v mezích dané listiny. Rotace koruny vyžaduje federaci monarchií. Forma vlády určuje funkci i zákonné pravomoci. Změna ústavy za hry vyžaduje politický proces.

Vliv jazykové politiky na postoj veřejnosti se počítá jen tam, kde místní hnutí nebo výchozí regionální údaje ukazují jazykovou rozmanitost. U vícejazyčné správy se zohledňují skutečně hrazené služby po měsíční uzávěrce. Při jediném úředním jazyku pomáhají pravomoci místních úřadů.

- **K vyřízení** obsahuje žádosti, odpovědné úřady, náklady, lhůty a postup při nečinnosti. Po návratu porovnej stav s posledním přečteným přehledem.
- **Rozhodnutí** ukazují, kdo rozhoduje, kolik hlasů je potřeba, případnou druhou komoru a prodlevu do účinnosti. Návrh posuzují členové, kteří mají mandát při hlasování. Po odvolání nemůžeš dokončit neschválený návrh pod starou pravomocí. Platně přijatý zákon zůstává v účinnosti podle svého harmonogramu.
- **Politická situace** ukazuje mandát, zdravotní stav, popularitu, stranické rozložení, ministry, zájmové skupiny a u monarchií i nástupnictví.
- **Program** sleduje skutečné dodávky, výdaje, výpadky, dostupné trasy a podporu vlády. První hodnocení přichází po 90 dnech. Nástupce může závazek převzít, upravit nebo stáhnout. Historie uchovává i původní cíl.
- **Diplomacie** rozlišuje uznání, tranzit, bankovní spojení a formální smlouvy. Zahrnuje mapu uznání, ústavu a protokol o předání. Přijetí do OSN vyžaduje nejméně devět hlasů Rady bezpečnosti bez veta stálého člena a dvě třetiny hlasujících ve Valném shromáždění.
- **Zpravodajství** závisí na schválených a financovaných místech, přístupu úřadu a stáří zprávy. Soukromé údaje nejsou součástí veřejného profilu státu.
- **Záznamy** oddělují rozhodnutí, zamítnutí, provedení, předání pravomocí a jednotlivá funkční období.

Při nepřítomnosti platí nastavené meze rezervy, úvěrů a delegace. Starší žádost o pomoc nemůže po vypršení lhůty automaticky přepsat pozdější přímý pokyn k rozpočtové prioritě. Útočná válka a změna ústavy vyžadují výslovné rozhodnutí. Zákonná obrana může pokračovat.

## Co přechází na nový stát

Obyvatelstvo a zařízení se vztahují k území. Dluh, peníze, nedoplatky, bankovní vklady a úvěry se dělí podle podílu obyvatel. Odděleně se vypořádávají vázané fondy, práva ke zdrojům a případné splátky původní vládě. Závěrky za již skončená období zůstávají původní vládě. Příjemci důchodů se odhadují z posledního vykázaného počtu podle podílu obyvatel. Model vede souhrnné nároky bez individuálních pracovních historií.

O možnosti ponechat si dřívější občanství a vzájemném právu pobytu a práce rozhodují obě vlády při dohodnutém rozdělení nebo pozdější smlouvou. Válka může pozastavit přeshraniční práci. Samotné uzavření hranice neruší občanství. Ozbrojené síly cizích států si zachovávají velení a strategické zbraně zůstávají pod oddělenou kontrolou.

Stát nejprve užívá dosavadní měnu. Vstup do měnové unie podléhá souhlasu členů. Vydání vlastní měny vyžaduje fungující správu a dostatek likvidních rezerv. Tuzemské účty se převádějí v poměru jedna ku jedné. Zahraniční závazky si ponechávají sjednanou měnu.

## Odchod z funkce a veřejná hra

Po ztrátě většiny lze podle ústavy vyjednat koalici nebo se vrátit do voleb z opozice. Při okupaci či převratu může následovat exil. Návrat závisí na stavu území a platnosti předchozího mandátu. Po smrti postavy se posuzuje oprávnění dědice, regentství nebo možnost nové kariéry ve stejném státě. V parlamentní monarchii změna panovníka sama o sobě neodvolává premiéra.

Jméno má 3 až 32 viditelných znaků. Server porovnává normalizované názvy, kontroluje nepovolená slova a záměny některých podobných písmen. Editor používá šest rozvržení a tři rozlišitelné barvy. Hráči mohou jméno nebo vlajku nahlásit. Správce může schválit neutrální náhradu a zakladatel může požádat o přezkum. Původní identita zůstává rezervovaná.

## Provoz a ověření

Veřejný profil je dostupný pod `/api/v1/worlds/world-2000/states/public/{polity}`, také s parametrem `date` pro stav k vybranému dni. Soukromé operace vyžadují přihlášení. Zápisy používají ochranu proti podvržení požadavku. Rezervace ověřuje aktuální větev, zůstatek a shodu nabídky. Příkaz kanceláře navíc kontroluje stát, účet a aktuální mandát. Při opakování stejného požadavku se vrací uložená účtenka. Změněný obsah pod stejným identifikátorem je zamítnut.

Vazba účtu a státu je v platební databázi. Simulační snímky uchovávají samostatný volitelný oddíl `PlayerStates`. Výsledek předání a vypořádání rezervace se zapisují společně. Při zálohování uchovej databázi včetně plateb a aktivních rezervací.

Po sestavení projektu v režimu Release lze cílené kontroly zopakovat z kořene repozitáře.

```sh
dotnet tests/WorldSim.Tests/bin/Release/net11.0/WorldSim.Tests.dll -class WorldSim.Tests.FoundingTests -class WorldSim.Tests.InterventionTests
npm --prefix web run test:ci -- states.spec.mjs
```
