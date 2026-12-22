# Světová válka ve World 2000

[Kontrola po úpravách](AUDIT-COALITIONS-AFTER.md) uvádí nové výsledky a zbývající omezení. Následující text popisuje původní verzi.

Audit z 15. prosince 2026 · pracovní verze nad `cbf8bba` se změnami koalic. Výsledky platí pro tuto verzi simulace.

**Jedna válka může mít téměř sto členů a může se na tuto velikost rozrůst postupně.** Hra ale stále řeší většinu důsledků podle původní dvojice. Zvlášť problematické jsou chybějící pravidla pro ztráty spojenců a rozdílné vymezení protivníků v diplomacii a obchodu. Nejdřív bych opravil tyto dvě chyby. Zvyšování pravděpodobnosti vstupu dalších států by zatím jen zvětšovalo jejich dopad.

## Co se skutečně odehrálo

Každý experiment začíná po stejném lednu příslušného světa. Sledované období je od 1. 2. 2000 do 1. 2. 2003. V tabulce je vždy jen válka vyvolaná testovací krizí. Přímá účast znamená alespoň jeden záznam v regionálním výpočtu nebo v seznamu přímo zapojených zemí vzdálené kampaně. I země bez takového záznamu může poskytovat jinou podporu.

| Scénář | Členové včetně původní dvojice | Přímo zapojeno celkem / nejvíc v jeden den | Dny kontaktu | Mír | Náklady v kronice v mld. USD |
| --- | ---: | ---: | ---: | --- | ---: |
| Vyvolaná krize, původní pakty | 22 | 22 / 22 | 118 | 5. 1. 2002 | 43,05 |
| Řetěz obranných smluv | 96 | 94 / 94 | 126 | 2. 3. 2002 | 25,48 |
| Společné vyhlášení, vzdálená kampaň | 97 | 95 / 95 | 126 | 2. 3. 2002 | 28,49 |
| Společné vyhlášení, regionální konflikt | 97 | 6 / 6 | 177 | 6. 1. 2001 | 1,58 |

**Postupný vstup funguje.** U původních paktů po umělém vyvolání krize vstoupilo 15 dalších zemí 6. února a pět 6. března. Ve zvlášť připravené síti smluv proběhlo pět vln. Následující počty zahrnují obě strany téže války.

| Datum v roce 2000 | 5. 2. | 6. 2. | 6. 3. | 5. 4. | 5. 5. | 4. 6. |
| --- | ---: | ---: | ---: | ---: | ---: | ---: |
| Nové státy | 2 | 22 | 24 | 24 | 23 | 1 |
| Celkem | 2 | 24 | 48 | 72 | 95 | 96 |

Při obou hromadných vyhlášeních podepsalo společné prohlášení 64 zemí včetně iniciátora. Druhou stranu tvořil původní obránce a 32 dalších zemí přijatých následující den. Čerstvá regionální krize se přitom při stejných vztazích 5. února uzavřela bez války. K ověření regionální větve jsem musel nastavit již pět dní trvající krizi. [Kontrola krize](../src/WorldSim.Simulation/WorldEngine.Opinion.cs#L61) znovu posuzuje podmínky před vyhlášením.

**Bez zásahu do hry** jsem v deseti bězích zaznamenal 46 nových mezistátních válek. Ve čtyřech bězích se největší konflikt rozrostl na 23 až 26 států. V žádném nedosáhl velikosti zátěžových testů. Deset tříletých úseků stejného výchozího světa nestačí k odhadu četnosti světových válek.

| Seed | 2000 | 2001 | 2002 | 2003 | 2004 | 2005 | 2006 | 2007 | 2008 | 2009 |
| --- | ---: | ---: | ---: | ---: | ---: | ---: | ---: | ---: | ---: | ---: |
| Nové mezistátní války | 6 | 4 | 7 | 6 | 5 | 3 | 5 | 4 | 3 | 3 |
| Nejvíce členů jedné války | 6 | 2 | 5 | 23 | 3 | 23 | 23 | 26 | 3 | 3 |

## Nálezy podle priority

### 1. Část aktivních spojenců nemá jak vykázat regionální ztráty

**Závažná chyba.** U tří ze šesti přímo zapojených států chybělo pravidlo pro danou zemi a region. Týkalo se to **404 z 935 záznamů země na frontě za den** (43,2 %). Jde o podíl nepokrytých záznamů. Z toho nelze odvodit počet chybějících obětí. Kronika uvedla 370 vojenských a 88 civilních úmrtí.

[Kalibrace](../src/WorldSim.Data/WorldCalibrationSecurity.cs#L36) vytváří pravidla pro původní účastníky a předem zadané mandáty. [Denní výpočet](../src/WorldSim.Simulation/ConflictRecoveryCalendar.cs#L16) doplňuje chybějící případy u vzdálené kampaně. V regionální větvi výpočet pro novou kombinaci země a regionu přeskočí.

**Oprava a test** — při první skutečné účasti doplnit chybějící pravidlo podle existující kalibrace. Zopakovat regionální běh a vyžadovat nulu nepokrytých záznamů, zachování individuálních výjimek a žádné dvojí účtování. Nulová ztráta po vyhodnocení je platný výsledek.

### 2. Obchod a diplomacie se neshodnou, kdo je protivník

**Závažná nekonzistence.** Za první rok vzdálené války 97 zemí zaznamenala hra dodávky průmyslového zboží u **332** dvojic protivníků a účtovanou energii u **205** dvojic. U regionální varianty to bylo 330 a 194. Počítám rozdílné dvojice bez ohledu na směr, pouze za celé měsíce na opačných stranách. Obě skupiny se mohou překrývat.

[Diplomacie](../src/WorldSim.Core/DefensePact.cs#L59) pokládá všechny členy opačných stran za protivníky. [Průmyslový obchod](../src/WorldSim.Simulation/IndustrialTradeMarket.cs#L47) a [energie](../src/WorldSim.Simulation/PowerTrade.cs#L26) kontrolují přímo vedené dvoustranné spory. Také [investiční riziko](../src/WorldSim.Simulation/CrisisDiplomacy.cs#L14) zohledňuje hlavně původní dvojici a u vzdálených kampaní část spojenců obránce.

**Oprava a test** — sjednotit stav vztahu pro každou dvojici ke dni transakce. Případné obchodní výjimky evidovat výslovně. Ověřit období před vstupem, během členství a po míru včetně neutrálního partnera. Pro následnou kalibraci oddělit přímé dopady od narušení tranzitu a služeb v okolních zemích. Tyto nepřímé vlivy dokumentuje [studie Světové banky o dopadech války v Sýrii](https://www.worldbank.org/en/region/mena/publication/fallout-of-war-in-syria). Její číselné odhady na celosvětový konflikt nepřenáším.

### 3. Jedna válka má příliš málo nezávislých míst děje

Členství samo nemusí znamenat přímou účast. Rozdíl 6 oproti 95 při stejném počtu členů má ale i konstrukční příčinu. [Regionální konflikt](../src/WorldSim.Simulation/SecuritySimulation.cs#L678) rozšiřuje jen seznam regionů původního sporu. [Noví spojenci](../src/WorldSim.Simulation/CollectiveDefense.cs#L219) dostanou na stávající frontě stejný výchozí podíl 5 %. Ve [vzdálené kampani](../src/WorldSim.Simulation/OverseasCalendar.cs#L183) proběhne jeden denní los pro celou kampaň. Při splnění podmínek má 16% pravděpodobnost a do téhož záznamu spojí všechny dostupné účastníky vybrané skupiny a obrany. Ve všech třech vzdálených variantách se do konce prvního roku napočítalo shodně 66 dní kontaktu. Používají stejný seed a úvodní dvojici.

Ve vzdálené válce 97 států kronika za celou epizodu uvádí 1 669 vojenských a nula civilních úmrtí. [Hlášení civilních škod](../src/WorldSim.Simulation/CivilDamageNews.cs#L25) v této větvi posuzuje jen země původní dvojice. Nula sama o sobě chybu nedokazuje. Omezený rozsah výpočtu ale neumožňuje výsledek zobecnit na všechna zasažená území.

**Zlepšení** — pod jednou válkou vést více regionálních konfliktů s vlastní dobou trvání, příměřím a dopadem na místní obyvatele. Ověřit, že klid v jednom regionu nezastaví druhý a že se každá škoda do součtu války započte jednou. V přehledu odlišit signatáře, přímo zapojené státy a poskytovatele pomoci.

### 4. Obranný pakt příliš snadno přenese konflikt na další členy

[Obranná rada](../src/WorldSim.Simulation/CollectiveDefense.cs#L41) umí vybrat pomoc, sankce, přímý vstup i odmítnutí. Aktivaci vnějšího obranného závazku ale odvozuje už z vyhlášení války a složení stran. V pokusu s původními pakty vstoupili první spojenci 6. února, první kontakt hra zapsala 17. února. Pro srovnání [výklad článku 5 od NATO](https://www.nato.int/en/what-we-do/introduction-to-nato/collective-defence-and-article-5) vyžaduje ozbrojený útok a žádost nebo souhlas napadeného spojence. Každý stát volí formu pomoci.

[Další jednání](../src/WorldSim.Simulation/CoalitionDiplomacy.cs#L17) probíhají po 30 dnech. Spojenec může přivést vlastního smluvního partnera, i když sám napaden nebyl. Odmítnutí nemá dobu platnosti. Při společném vyhlášení proběhne nabídka, rozhodnutí i vstup v jednom dni. Navíc se seznam stran mění během abecedně řazené smyčky. U dvou kandidátů se vzájemným paktem a opačnými preferencemi tak může pořadí ovlivnit výsledek. Poslední bod plyne ze čtení kódu a zaslouží samostatný test.

**Zlepšení** — oddělit konzultaci, splnění podmínek konkrétní smlouvy a dobrovolný vstup. Zaznamenat důvod odmítnutí a nabídku obnovit při změně okolností. Vyhodnocovat nabídky ze stejného stavu a střety závazků rozhodnout až potom. Pro hráče sloučit 63 současných vstupů do jedné zprávy s rozbalovacím seznamem.

### 5. O míru rozhodují hlavně dva státy

[Přijetí míru](../src/WorldSim.Simulation/ConflictEvolution.cs#L17) sleduje souhlas dvou delegací a případných vnitřních frakcí. [Společné vypořádání](../src/WorldSim.Simulation/SecuritySimulation.cs#L514) koordinuje více samostatných sporů v jedné kampani. Další [signatář jedné války](../src/WorldSim.Core/DefensePact.cs#L29) vlastní hlas ani datum odchodu nemá. Ukončení účasti na konkrétní frontě jeho členství v celé válce neruší.

**Zlepšení** — přidat možnost odchodu, samostatného příměří a vyjednaného závazku ke společnému míru. Historický příklad dává [diplomatický záznam USA k deklaraci z roku 1942](https://history.state.gov/historicaldocuments/frus1945v09/d1116). Signatáři se výslovně zavázali neuzavírat separátní mír a současně mohli mít odlišné okruhy protivníků. Ověřit případ, kdy jeden člen odejde a zbytek pokračuje se zachovanou historií.

### 6. Výdaje v kronice jsou odhad

[Výpočet nákladů](../src/WorldSim.Simulation/ConflictCharges.cs#L62) každému přímo zapojenému státu připíše za den kontaktu čtvrtinu jeho poměrného denního obranného rozpočtu. Váhy rozdělují částku mezi války. Při jediné válce výši částky nemění. Hra přitom údaj označuje jako [dodatečné výdaje](../web/src/StationsPanel.vue#L132). Rozdíl mezi náklady 22 a 97 států tak částečně závisí na tom, které státy se připojily. Doporučuji zobrazit „Odhad nákladů konfliktu“ a skutečné platby ověřovat proti účetním záznamům odděleně.

| Rozdíl součtu reálné produkce celého světa vůči párové kontrole | Prvních 12 měsíců | Celých 36 měsíců |
| --- | ---: | ---: |
| Vyvolaná krize, původní pakty | −0,223 % | −0,450 % |
| Řetěz smluv | −0,224 % | −0,389 % |
| Společné vyhlášení, vzdálená kampaň | −0,122 % | −0,220 % |
| Společné vyhlášení, regionální konflikt | −0,00013 % | −0,006 % |

Každá kontrola zachovává upravené vztahy, pakty i podporu vlád, vynechává úvodní krizi. Výpočet je `100 × (součet RealOutputUsd ve variantě / součet v kontrole − 1)` při [výchozích kurzech](../src/WorldSim.Simulation/WorldEngine.Development.cs#L118). Do rozdílu vstupují i následné události a další konflikty. Tento ukazatel neříká, o kolik klesla produkce v postiženém regionu. Pro kalibraci bych doplnil samostatná srovnání zasažených regionů, ostatních členů a neutrálních států.

## Reprodukce a meze auditu

[Auditní skript](../scripts/coalition-audit.cs) běží z kořene repozitáře v .NET 11. Používá běžný denní krok `WorldEngine.Advance` v paměti. [Výběr výsledků po 12 a 36 měsících](https://github.com/divadss/geopolitician/blob/600381482aaac974fa3010e969cc6d41f4711742/docs/calibration/coalition-audit.csv) obsahuje 19 variant včetně kontrol. Úplný měsíční výpis vrací skript jako JSON po řádcích. Při souběžném běhu se může lišit pořadí řádků.

```powershell
$env:WORLDSIM_AUDIT_SEED = '2000'
dotnet run -c Release --file scripts/coalition-audit.cs -- 36
foreach ($seed in 2001..2009) {
    $env:WORLDSIM_AUDIT_SEED = "$seed"
    dotnet run -c Release --no-build --file scripts/coalition-audit.cs -- 36 baseline
}
Remove-Item Env:WORLDSIM_AUDIT_SEED
```

- `baseline` ponechává svět bez zásahu. Čísla seedů označují varianty náhody. Všechny běhy začínají v roce 2000.
- `natural` zachovává původní pakty, vlády a vztahy ostatních zemí. Nastavuje vztah FJI a CZE na −100 v obou směrech a vyvolá jejich krizi. Výběr zemí slouží k reprodukci herních větví a nemá předpovídat chování skutečných států.
- `remote` (FJI a CZE) a `regional` (CZE a SVK) nastavují podporu dotčených vlád na 100, krajní vztahy k dvěma hlavním státům a jediný obranný pakt. Kandidáty tvoří prvních 64 a dalších 32 zemí podle kódu s kladným počtem aktivních příslušníků mimo původní dvojici. `regional-fresh` se liší jen stářím krize.
- `cascade` používá FJI a CZE, 24 paralelních řetězů po čtyřech dvoustranných smlouvách, vysokou podporu vlád, přátelské vztahy mezi sousedy v řetězu a počáteční neutrální vztah ostatních členů k iniciátorovi. Přípona `-control` označuje běh bez vyvolání krize. Dalším událostem se nebrání.
- `newWars`, `entries` a `peak` sledují celý svět od 1. února. Počítají nové mezistátní epizody, nové vstupy po dvojicích země a epizody a největší počet současných členů včetně původní dvojice. Samostatné historické mandáty na frontách do členství nezahrnuji. `members`, `active`, `entryDates` a údaje z kroniky patří pouze vyvolané válce. Vstupy v `entryDates` nezahrnují původní dvojici. Prázdné datum a nulová účast v kontrole znamenají, že nebyla vyvolána testovací epizoda.
- Ve všech 19 bězích prošly kontroly duplicit, data vstupu, překryvu stran kampaně, součtu regionálních podílů a měsíčního `CanRestore`. Nebyla zachycena dvojice současně spojená a znepřátelená v různých sledovaných válkách. Opakování tří variant (`natural`, `remote`, `regional`) dalo po 12 a 36 měsících stejné společné ukazatele. Plné uložení a načtení přes databázi, výkon rozhraní a vývoj po třetím roce tento audit neověřuje.
