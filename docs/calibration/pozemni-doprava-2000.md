# Pozemní doprava k 1. lednu 2000

Ve [World 2000](../TRANSPORT.md) má 810 regionů ve 33 zemích alespoň jeden dopravní podklad za rok 1999. Evropské statistiky pokrývají 758 regionů, americké dalších 52. [Eurostat](https://ec.europa.eu/eurostat/cache/metadata/en/tran_r_esms.htm) v oddílech 4 a 18.5 uvádí stav k 31. prosinci a pro míru automobilizace používá obyvatelstvo k 1. lednu dalšího roku.

## Automobilizace v Evropě

Základem je [regionální řada osobních aut](https://ec.europa.eu/eurostat/api/dissemination/statistics/1.0/data/tran_r_vehst?lang=en&freq=A&sinceTimePeriod=1999&untilTimePeriod=2000) pro kategorii CAR. Hra použije hodnotu za rok 1999. V Bulharsku, na Islandu a v Norsku doplňuje chybějící údaj z [národní řady](https://ec.europa.eu/eurostat/api/dissemination/statistics/1.0/data/road_eqs_carhab?lang=en&freq=A&sinceTimePeriod=1999&untilTimePeriod=2000). Registrace určuje výchozí vozový park. Skutečné využití aut, ceny a spotřebu paliv počítá simulace.

| Podklad | Regionů | Použití |
| --- | ---: | --- |
| Míra za stejný region | 92 | Přímo na tisíc obyvatel. U Ceuty a Melilly jde o odhad označený příznakem e. |
| Počet vozidel za stejný region | 9 | Podíl na obyvatelstvu regionu v úvodním stavu. |
| Míra za širší statistickou oblast | 357 | Kalibrace místních odhadů na vážený průměr. |
| Počet vozidel za širší statistickou oblast | 92 | Kalibrace na počet vozidel v celé skupině. |
| Národní míra | 202 | Kalibrace na národní průměr. Grónsko, Faerské ostrovy, Špicberky a Bouvetův ostrov zůstávají mimo příslušnou skupinu. |

V Evropě se údaje o autech uplatní v 752 regionech. Registrovaných 1 031 aut na tisíc obyvatel v Aostě přesahuje mez 800 pro místní provoz. Výkaz pro tuto oblast zůstává v evidenci, návaznost na dopravu řeší původní odhad. [Eurostat popisuje](https://ec.europa.eu/eurostat/statistics-explained/index.php?title=Transport_statistics_at_regional_level) u novějších výkazů možné zkreslení místem registrace. Rozsah tohoto vlivu v roce 1999 není ověřený.

Kde více regionů sdílí jeden údaj, původní místní odhady se stejným poměrem přiblíží k nule nebo k 800, až průměr vážený obyvatelstvem odpovídá zdroji. Pořadí místních odhadů se zachová. Například Bratislavský kraj má 352 aut na tisíc přímo, zatímco 231 je společný údaj pro Trnavský, Trenčínský a Nitranský kraj. Po zahájení hry se cílová automobilizace mění úměrně změnám původního odhadu podle příjmů a přístupnosti sítí. Každý měsíc se uplatní jedna dvaasedmdesátina rozdílu mezi aktuálním stavem a cílem.

## Evropské dálnice a železnice

[Eurostat vykazuje délky v kilometrech](https://ec.europa.eu/eurostat/api/dissemination/statistics/1.0/data/tran_r_net?lang=en&freq=A&sinceTimePeriod=1999&untilTimePeriod=2000). Záznam MWAY ovlivňuje 161 regionů, RL pro celkovou délku železničních tratí 57 regionů. Skupiny se překrývají. Hlášená nula za celé území platí i pro všechny jeho části. Pokud délka chybí nebo je kladná jen za širší skupinu, místní odhad se zachová. Pro Bratislavský kraj je tak dostupná délka dálnic, železnice má v roce 1999 jen celoslovenský údaj.

Model odhaduje dostupnost sítě na stupnici 0 až 100 výrazem `100 × (1 − exp(−2 × dosah × délka / plocha))`. Vychází z plochy koridoru s možností překryvu. Na obě strany od dálnice předpokládá dosah 20 km, od tratě 5 km. Tyto vzdálenosti jsou herní odhady. Poloha sjezdů, stanic a obyvatel uvnitř regionu může skutečnou dostupnost změnit. Například pro Prahu vstupuje do výpočtu 10 km dálnic a 184 km železnic. Nulová délka dálnic dovoluje jízdu po běžných silnicích. Nulová délka tratí znamená nulový železniční výkon v daném regionu.

## USA a Portoriko

[Registrace FHWA za rok 1999, MV-1](https://www.fhwa.dot.gov/ohim/hs99/tables/mv1.pdf) dávají pro 50 států a federální distrikt 132 432 044 osobních aut. Ta zahrnují soukromé, firemní i veřejné vozy. Registrační rok se může od kalendářního lišit až o měsíc. Portoriko má samostatných 2 048 388 aut a do amerického součtu se nepřičítá. Ostatní zámořská území si zachovávají místní odhady.

[HM-20](https://www.fhwa.dot.gov/ohim/hs99/tables/hm20.pdf) rozlišuje délku Interstate mimo města a ve městech a další městské dálnice a rychlostní silnice. Součet těchto tří kategorií přepočítáváme z mil na kilometry jako odhad délky dálnic v 49 státech a federálním distriktu. U Aljašky a Portorika ponecháváme původní odhad kvůli [výjimce z technických standardů](https://www.fhwa.dot.gov/Tea21/pl105178.pdf#page=28). Další kapacitní tahy na venkově nelze z publikovaných kategorií spolehlivě oddělit.

[VM-2](https://www.fhwa.dot.gov/ohim/hs99/tables/vm2.pdf) udává jízdy všech vozidel v jednotlivých státech. [VM-1](https://www.fhwa.dot.gov/ohim/hs99/tables/vm1.pdf) rozlišuje typ vozidla jen za celou zemi včetně federálního distriktu. Odhad ujetých mil osobními auty pro každý stát vychází z podílu 584 849 / 1 063 630 mimo města a 984 421 / 1 627 705 ve městech. Součet odpovídá 1 569 270 milionům vozomil osobních aut. Státy s průjezdním provozem mohou vykazovat vysoký nájezd na jedno registrované auto. Převod na aktivitu obyvatel je přibližný. Dodávky, SUV a další vozidla ve zvláštním sloupci VM-1 se do osobních aut nezapočítávají.

Americká spotřeba osobních aut 73 160 453 tisíc amerických galonů odpovídá přibližně 10,97 l na 100 km. [NIST](https://www.nist.gov/pml/special-publication-811/nist-guide-si-appendix-b-conversion-factors/nist-guide-si-appendix-b8) uvádí 1,609344 km na míli a 3,785412 l na americký galon. Pro jednotlivé státy předpokládáme stejnou výchozí spotřebu na kilometr. Při změnách silniční sítě pak reaguje na změnu její kvality a dostupnosti. Portoriko nemá samostatný rozpad výkonů podle typu vozidla, ponechává si odhad nájezdu a spotřeby.

Před přičtením skutečných turistických jízd se od základního nájezdu v těchto 51 regionech odečítají odhadované kilometry návštěvníků. Odhad používá roční poptávku na spojeních ve scénáři a stejných 85 km na každém silničním konci cesty či 25 km u domácího trajektu při obsazenosti 2,2 cestujícího. Regionální spotřeba dál podléhá omezení výchozího objemu ropných produktů a aktuální dostupnosti paliva.

## Kontroly a omezení

[Evropská dávka](../../data/research/inbox/m3-transport/europe-regional-motorisation-and-land-networks-1999/packet.json) a [americká dávka](../../data/research/inbox/m3-transport/usa-state-registrations-road-length-and-passenger-mileage-1999/packet.json) obsahují hodnoty, územní přiřazení a odkazy. Příkaz `node scripts/prepare-land-transport-2000.mjs` ověří přiřazení a rozdíly proti součtům a vytvoří [katalog](../../data/catalogs/land-transport-2000.json). Každý herní region může být pouze v jedné skupině. Používají se zpětné řady v územích [NUTS](https://ec.europa.eu/eurostat/web/nuts/correspondence-tables). Menší změny hranic zůstávají zdrojem nejistoty.

Součet regionálních registrací se v Česku od národního údaje liší o −100 aut, v Polsku o +300 a na Slovensku souhlasí. Součty délek dálnic v těchto třech zemích odpovídají výkazům, v Česku a Polsku souhlasí i délky tratí. Italský rozdíl −38 864 aut a španělský −10 000 aut vyžadují další ověření. Rozdíly nepřipisujeme konkrétním regionům. Národní tabulky se někdy liší i v definici nebo revizi. Například u Rumunska vychází v regionální řadě 120 aut na tisíc obyvatel a v čistě národní řadě 133. Přednost má regionální řada.

[Test dvou měsíčních uzávěrek](../../tests/WorldSim.Tests/RegionalTransportTests.cs) porovnává výchozí počty i vážené průměry, jízdy aut, výkon železnic, spotřebu paliva a skutečné stavební výdaje.
