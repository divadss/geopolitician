# Přístavy a návazná doprava ve World 2000

## Pokrytí

Kontrola používá společné hrany polygonů z atlasu. Na každé oddělené pevnině se pro každý stát s pobřežím vyžaduje alespoň jeden otevřený civilní přístav. Ostrov s více regiony může sdílet přístav. Ostrovy spojené v jediném regionu zastupuje společný bod. Test v [port-anchors.spec.mjs](../../web/tests/port-anchors.spec.mjs) kontroluje stav načtený přes API a souřadnice na vykresleném pobřeží, jezeře nebo řece.

Základ tvoří [historický atlas](../../data/catalogs/transport-2000.json) a dva terminály scénáře. Příkaz `node scripts/prepare-port-regions.mjs` obnoví přiřazení podle polygonů ve správné zemi. U bodů mimo pobřeží je mezní vzdálenost 25 km. Dva nezařazené pobřežní body zůstávají pouze v atlasu. Tanjong Pagar je přiřazen centrální části Singapuru. V regionu s více přístavy se vybere terminál scénáře nebo místo s nejvyšším počtem kontejnerových lodí a poté podle nákladu.

[Doplňkový registr](../../data/catalogs/island-ports-2000.json) obsahuje pevná místa. Identifikátory s částí `wpi` odpovídají INDEX_NO v [archivu World Port Index](https://services9.arcgis.com/j1CY4yzWfwptbTWN/arcgis/rest/services/WorldPortIndex_WFL1/FeatureServer/0). Část `un` označuje kód z [UN/LOCODE](https://datahub.io/core/un-locode) s funkcí přístavu. Tyto zdroje dokládají polohu, datum provozu v roce 2000 se u dodatečných míst předpokládá. Místa s označením `regional` používají ručně přiřazený region a orientační polohu. U odlehlých ostrovů bez doloženého terminálu zastupuje minimální obsluhu scénářové přístaviště s příznakem `landing`. Poloha i kapacita jsou modelové. Hra za běhu další terminály podle poptávky nezakládá.

Přístavy na obou koncích Cookova průlivu vycházejí z [přehledu novozélandského ministerstva dopravy](https://www.ansr.transport.govt.nz/assets/Uploads/DTCC-WP-C15-Cook-Strait-ferries-June-2023.pdf#page=14). Pro Savusavu slouží [dobový popis přepravy na Fidži](https://www.electricscotland.com/Independence/sip/fiji.pdf#page=211), pro Moroni a Mutsamudu [zpráva MMF](https://www.elibrary.imf.org/view/journals/002/1994/006/article-A001-en.xml). Letiště Cagliari-Elmas na Sardinii dokládá [ročenka ENAC](https://www.enac.gov.it/app/uploads/2024/04/Annuario2003.pdf#page=158), souřadnice jsou z [OurAirports](https://ourairports.com/airports/LIEE/).

## Simulace

Region bez přístavu využívá nejbližší domácí přístav dostupný po zemi. Pokud chybí, použije zahraniční přístav na téže pevnině. Obchodníci sdílejí jeho kapacitu s místními zákazníky. Nákladní účty zůstávají u kupujícího a prodávajícího. Pozemní přeprava k přístavu se dělí mezi oba konce úseku a vstupuje do spotřeby paliv. Jídlo se eviduje v jediné souhrnné jednotce. Kaspické přístavy sdílejí samostatnou vodní oblast. Pro oceánský obchod se vyžaduje dosažitelný oceánský přístav.

Počet obyvatel slouží ke kalibraci kapacity známého místa. Výchozí měsíční kapacita jídla je počet obyvatel dělený 40 000 s místním koeficientem a minimem 0,02. Dovozní smlouvy mohou kapacitu zvýšit. Na trajekty připadá 2,5 % obyvatel regionu za měsíc. Malé přístaviště má nejvýše 500 míst, 0,25 jednotky jídla a 0,025 nákladní jednotky za měsíc. Objem i jízdní řády jsou herní odhady.

Trajektová trasa vyžaduje dva přístavy a vodní úsek do 550 km. Délka přípojné cesty je vzdálenost středu regionu od terminálu násobená 1,2. Jízdné za návaznou dopravu činí 0,025 USD/km. Pobyt se účtuje v cílovém regionu. Cesta na letiště nepřeskakuje vodu.

## Osobní vlaky

Hra vybírá vlak od 60 km pouze mezi regiony zahrnutými do stejného doloženého koridoru. Dostupnost koridoru je regionální zjednodušení včetně přesunu na nádraží. Přesná spojení jednotlivých stanic a jízdní řády se nevyhodnocují. Podkladem jsou [české dálkové trasy](https://cdn.palmknihy.cz/prod-media-assets/01HJ1NQMYRC0605ZNPSV771S65/book_385793_51.pdf#page=8), [Vindobona](https://www.vlaky.net/upload/images/reports/004784/vlastni_jmena_vlakovych_spoju_na_uzemi_cr.pdf#page=323), [Eurostar](https://mediacentre.eurostar.com/mc_view?article_Id=ka43z000000kMn9AAE&language=uk-en), [Tókaidó](https://global.jr-central.co.jp/en/company/ir/annualreport/_pdf/annualreport2022.pdf#page=4), [zastávky japonských vlaků](https://japanrailpass.net/assets/pdf/Shinkansen_En_web_20250226.pdf#page=1), [Western Railway](https://wr.indianrailways.gov.in/ministry/our-performance/preview/406) a [historická trasa Transsibiřské magistrály](https://www.en.wildrussia.travel/WRTrsib/history.htm). Pro ostatní pozemní přesuny se používá silnice.
