# Rozmístění jednotek a přímý boj

Údaj o počtu vojáků na linii odpovídá na otázku, kdo drží jednotlivé úseky. Do počtu vojáků v přímém boji se z nich za daný den zahrnou pouze ti, jejichž úsek zaznamenal alespoň jednu hodinu střetu. Hlášení zachycuje nasazení do dnešních operací. Ztráty se vypořádávají v následném kroku.

## Od denního stavu k poloze

1. `FieldOperations.Deploy` sloučí příspěvky stejného státu a útvaru na jedné straně téže fronty. Posily na cestě nemají pozici. Zbytek bez známého členění dostane jedinou souhrnnou značku. To umožňuje zpracovat i nestátní síly.
2. Pro každý útvar platí **přítomní = na linii + podpora + začleňované posily + záloha**. Z podílu posil ve výcviku se stejně jako v rozpočtu sil dočasně vyčleňuje 32 %. Kumulativní zaokrouhlování zachovává celočíselný součet. Součet příspěvků k úseku se musí rovnat počtu vojáků příslušné strany v tomto úseku.
3. Je-li dostupné včerejší hlášení, mají přednost dosavadní pozice. Mezery zaplňují odpočatější a připravenější útvary. Dodatečné střídání vyžaduje rozdíl únavy alespoň 0,12 a je omezeno denní kapacitou rotace. Únava útvaru roste o 0,005 za hodinu kontaktu váženou podílem přítomných v daném úseku. Část mimo linii odpočívá podle zásobování. Hlídky na klidných úsecích obnovují síly poloviční rychlostí. Příchozím posilám se počítá únava z přesunu, dosavadní zátěž na frontě zůstává u původních vojáků. Do připravenosti na začátku dne vstupuje větší ze dvou zátěží, únava při přesunu v procentech převedená na podíl nebo dosavadní únava z bojů přepočtená na aktuální stav útvaru.
4. Útvar má pořadové číslo v rámci strany a bitvy. Navazující hlášení stejného útvaru přebírá číslo a poslední bod. Po mezeře nevzniká šipka přes chybějící dny. Příčnou polohu určuje medián obsazených míst. Záloha si drží předchozí směr nebo se řadí za těžiště fronty. Do druhé linie se řadí útvary s méně než polovinou přítomných vpředu, pokud tam mají alespoň jednoho vojáka.
5. Bod se posune za držený okraj o 0,028, 0,095 nebo 0,19 rozměru fronty podle zařazení do první linie, druhé linie nebo zálohy. Odstup je nejvýše 45 % držené hloubky. Atlas bod promítá na souš příslušného regionu, odečítá jezera a ořezává šipky na hranicích. Při kolizi popisků zůstává značka spojená s bodem. Na jedné značce lze sloučit jen útvary stejné strany jedné bitvy.

Souřadnice, odstupy, číslování a symboly jsou schematické herní údaje. Symbol vychází z mobility a provozuschopné techniky útvaru na začátku dne. Pro převahu tanků, transportérů nebo děl se vyžaduje alespoň jeden příslušný kus na sto přítomných osob. Stav zásobování platí pro celou stranu v této bitvě. U skupin se připravenost a únava váží počtem přítomných osob. Neznámá připravenost zůstává neznámá.

## Hranice, zábor a pás bez kontroly

Denní hlášení přiděluje v každém úseku stranám podíly `A` a `B`. Mezi nimi zůstává pás o šířce `max(0, 1 − A − B)`. Linie kontaktu prochází jeho středem. Legenda pro celé bojiště uvádí aritmetický průměr stejně širokých úseků. Při zvětšení jednotlivého úseku se jmenovatel v legendě nemění. Z velikosti šrafované plochy na obrazovce nelze odvozovat výměru v km².

Zábor určuje příslušnost místních stran vůči svrchovanému státu ke dni hlášení. Při protiútoku může být okupantem i dosavadní správce. U domácího konfliktu se ukazuje kontrola opozice. Pokud nelze svrchovaný stát přiřadit k místním stranám nebo v regionu probíhá více bitev najednou, společná mapa neurčuje okupanta. Historie pracuje vždy s vybranou bitvou a datem.

Převod státní příslušnosti má účinek od prvního dne platnosti dohody. Po změně zůstane u regionu uložená předchozí příslušnost včetně doby její platnosti až do dne před změnou. Čtení historie tak zohlední i opakované převody, pozdější navrácení regionu a změny civilního správce. Okupační posádka sama o sobě hranice neposune. Starší uložené stavy bez tohoto záznamu umožňují rozlišit pouze změny, které jsou v nich ještě doložené.

Atlas od přiblížení 5 používá celý obrys regionu v orientaci fronty. Každý příčný řez odečte jezera, vnitřní otvory a moře. Úseky se dělí rovnoměrně po dostupné souši v šířce fronty. Mezi středy úseků se poloha obou držených okrajů interpoluje. Je-li pás užší než ve středu úseku, přepočte se odstup útvaru poměrně k dostupné hloubce. Pokud jedna strana drží celou hloubku ve všech úsecích, uvnitř regionu se čára nekreslí. U omezeného bojiště zůstává zábor i tehdy omezen na pás fronty.

## Kdy dochází ke střetu

Obě strany musí obsadit úsek a tempo musí být kladné. Hlavní směr, případný druhý směr soustředění sil, obklíčené úseky a omezené střety drží kontakt při splnění těchto podmínek. Jinde se porovnává stabilní denní los pro bitvu a úsek s pravděpodobností

```text
p = 0,18 + 0,49 × tempo + 0,24 × hustota + 0,12 × včerejší kontakt
    + 0,08 × |setrvačnost| − 0,12 × členitost − 0,10 × (1 − příznivost počasí)
```

Hustota vychází ze slabší strany a dosahuje maxima při 65 vojácích na kilometr. Výsledek se omezí na 5 až 97 %. Koeficienty jsou pracovní odhady pro simulaci. Herní rozhodování nezohledňuje budoucí průběh skutečných válek.

V klidném úseku obsazeném z obou stran lze budovat opevnění. Kontrola území a sporný pás se nemění. Přímé ztráty a zkušenost se vážou na nasazení v bojujících úsecích. Nepřímá palba může zasáhnout i týl. Při kapitulaci v obklíčení se vychází z příslušných pozic. Pro starší uložené stavy bez rozpisu zůstává dostupný souhrnný výpočet. Měsíční hlášení odděluje dny kontaktu od ostatních dnů operací.

## Kontrolní běhy

Srovnání s revizí `c4f3052` používá stejná data a stejné výchozí podmínky. Ve scénáři World 2000 proběhlo pro každý z parametrů `EventSeed` 2000, 2001 a 2024 čtyřicet denních kroků od začátku hry bez zásahu hráče. Po každém kroku se kontrolovaly všechny neuzavřené a nepozastavené fronty mimo příměří s denním hlášením.

| Kontrola | Původní stav | Po úpravě |
| --- | ---: | ---: |
| Denní hlášení | 480 | 480 |
| Úseky za všechny dny | 4 428 | 4 428 |
| Úseky s přímým bojem | 4 428 | 2 477 |
| Hlášení s klidnými i bojujícími úseky | 0 | 473 |
| Osobodny na linii | 10 692 912 | 10 729 228 |
| Osobodny v přímém boji | 10 692 912 | 6 690 061 |

V novém běhu se součty shodovaly ve všech úsecích. Kontrola vůči polygonům regionů a jezer našla na souši všech 1 447 denních poloh útvarů, 240 souhrnných poloh a 4 428 bodů úseků. Dalších 1 412 záznamů se týkalo teprve přesouvaných posil.

Delší kontrola se stejnými třemi hodnotami `EventSeed` zahrnovala 366 kroků na běh. V 2 083 hlášeních souhlasily součty ve všech 24 170 úsecích. Z 20 025 poloh bylo 19 401 přiřazených útvarům a 624 souhrnných. Všech 18 194 návazných dvojic poloh stejného útvaru mělo stejné označení a přesný odkaz na předchozí bod. Během kontroly došlo třikrát ke změně počtu úseků a 41krát k přechodu mezi vnitřní linií a okrajem regionu.

Při promítnutí 2 083 hlášení na mapu leželo všech 20 025 poloh na souši. V 7 345 případech bylo možné ověřit, že bod leží na vlastní straně vnitřní linie mimo pás bez kontroly. V dalších 6 156 případech byla linie na okraji regionu a v 6 524 případech daná strana v úseku nedržela žádnou hloubku. Ve všech 1 201 hlášeních se záborem bylo možné přiblížit úsek s největším záborem.

Samostatná zkouška v `web/verify-tiles.mjs` prověřuje i regiony, kde během těchto běhů nevznikla fronta. Pro každý region ověří 20 zkušebních bodů při různých směrech a šířkách fronty, 16 středů úseků i vnitřní bod každého dílu záboru a pásu bez kontroly. Kontroluje příslušnost k regionu i vyloučení vodní plochy včetně ostrovů uvnitř jezer.

Pro samostatnou kontrolu souběžných front slouží uměle zahájené zátěžové scénáře. Po sestavení v režimu Release je lze zopakovat z kořene repozitáře.

```sh
dotnet src/WorldSim.Cli/bin/Release/net11.0/WorldSim.Cli.dll front-audit data/scenarios/00-world.json 90 2000 --multi
```

| Dvojice | Dny kontaktu v obou bězích | Nejvíce souběžných front | Osobodny v kontaktu dříve | Osobodny v kontaktu nyní | Padlí pozemních sil dříve | Padlí pozemních sil nyní |
| --- | ---: | ---: | ---: | ---: | ---: | ---: |
| RUS / UKR | 85 | 4 | 12 707 609 | 10 012 961 | 23 614 | 20 171 |
| IND / PAK | 84 | 4 | 10 697 145 | 7 855 726 | 15 909 | 12 598 |

V obou případech se zmenšil podíl vojáků vystavených přímému boji při stejném počtu dnů kontaktu. Výsledky popisují změnu chování modelu v těchto bězích. Pro posouzení věrohodnosti absolutních ztrát je nutná samostatná kalibrace.
