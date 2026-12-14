// Rebuild the embedded World 2000 industrial benchmarks solely from checked-in records.
// Run node scripts/calibrate-industrial-accounts.mjs [--check] from the repository root.
import { readFileSync, writeFileSync } from 'node:fs';
import assert from 'node:assert/strict';

const read = file => JSON.parse(readFileSync(file, 'utf8').replace(/^\uFEFF/, ''));
const opening = read('data/catalogs/opening-calibration-2000.json');
const sources = new Set();
const sum = values => values.reduce((a, b) => a + b, 0);
function series(file, key = r => r.id) {
    sources.add(file);
    const result = new Map();
    for (const r of read(file).records) {
        if (!r.period.start.startsWith('2000-') || typeof r.value !== 'number') continue;
        const id = key(r);
        assert(!result.has(id), 'Duplicate record ' + id);
        result.set(id, r.value);
    }
    return id => {
        assert(result.has(id), 'Missing record ' + id);
        return result.get(id);
    };
}
const records = (topic, batch) => 'data/research/inbox/m5-' + topic + '/' + batch + '/packet.json';
const accounts = name => series(records('sector-accounts', name), r => r.subject.id + '.' + r.metric);
const national = accounts('cze-symmetric-input-output-and-cze-deu-sector-accounts-1999-2001');
const german = accounts('deu-destatis-symmetric-io-and-domestic-imported-use-1999-2001');
const japanese = accounts('jpn-input-output-producer-and-purchaser-prices-2000');
const research = records('real-economy', 'cze-deu-nor-national-benchmarks-1999-2003');
sources.add(research);
const rd = read(research).records;
// Use the last common GERD/BERD observation available at opening. Norway has a gap in 2000.
const businessResearch = {};
for (const [country, year] of [['CZE', 2000], ['DEU', 2000], ['NOR', 1999]]) {
    const observed = metric => rd.find(r => r.subject.id === country && r.period.start === year + '-01-01'
        && r.metric === 'rd.gerd.' + metric && r.unit === 'percent_of_GDP').value;
    businessResearch[country] = observed('business-sector.share-gdp') / observed('share-gdp');
}

// These are row identifiers in each packet. The German ordinals differ from CPA codes.
// The sampled columns cover only part of each manufacturing aggregate. Residual output
// stays in the simulation's allocation, including branches without a direct counterpart.
const czech = {
    Metals: ['c24', 'c25'], Chemicals: ['c20', 'c21', 'c22'], Machinery: ['c28'],
    Vehicles: ['c29', 'c30'], Electronics: ['c26', 'c27'], Textiles: ['c13-15']
};
const germany = {
    Metals: ['28', '30'], Chemicals: ['24'], Machinery: ['31'],
    Vehicles: ['36'], Electronics: ['32'], Textiles: ['12']
};
const manufacturing = ['c10-12', 'c13-15', 'c16', 'c17', 'c18', 'c19', 'c20', 'c21', 'c22',
    'c23', 'c24', 'c25', 'c26', 'c27', 'c28', 'c29', 'c30', 'c31-32', 'c33'];
const cz = (code, item) => national('CZE.economy.sector.nace-' + code + '.input-output.' + item);
const de = (code, item) => german('DEU.economy.io.production.' + code + '.' + item);
const jp = (sector, item) => japanese('JPN.economy.sector.' + sector + '.' + item);
const map = (obj, convert) => Object.fromEntries(Object.entries(obj).map(([k, v]) => [k, convert(v)]));
function profile(id) {
    const japan = id === 'JPN';
    const czechia = id === 'CZE';
    const broad = (sector, metric) => japan ? jp(sector, metric)
        : national(id + '.economy.sector.' + sector + '.national-accounts.' + metric);
    function distribution(metric, io) {
        const mine = broad('mining', metric);
        const building = broad('construction', metric);
        const total = mine + building + broad('manufacturing', metric);
        const partial = japan ? {} : czechia
            ? map(czech, rows => sum(rows.map(r => cz(r, io))) / sum(manufacturing.map(r => cz(r, io))))
            : map(germany, rows => sum(rows.map(r => de('cpa-' + r, io))) / de('manufacturing-and-recycling', io));
        assert(sum(Object.values(partial)) <= 1);
        return { mining: mine / total, construction: building / total, manufacturing: partial };
    }
    // Imported intermediates and the total are in the same valuation for each source.
    // Product-origin investment is unsuitable for allocating the buying industry's spending.
    function use(rows) {
        const get = item => sum(rows.map(r => czechia ? cz(r, item) : japan ? jp(r, item) : de(r, item)));
        const used = get(czechia ? 'intermediate-consumption.basic-prices' : 'intermediate-consumption.producer-prices');
        const imports = get(czechia ? 'intermediate-consumption.imported.basic-prices' :
            japan ? 'intermediate-consumption.imported' : 'intermediate-consumption.imported.cif');
        const domestic = get(czechia ? 'intermediate-consumption.domestic.basic-prices' : 'intermediate-consumption.domestic');
        assert.equal(imports + domestic, used);
        // Japan has a complete goods matrix. Its manufacturing row isolates the
        // manufactured component of inputs used by factories and construction.
        const exposed = japan ? get('intermediate-input.manufacturing.producer-prices') : used;
        return { imported: imports / used, intensity: exposed / get('gross-output') };
    }
    const inputs = map(czechia ? czech : germany, rows => use(japan ? ['manufacturing']
        : czechia ? rows : rows.map(r => 'cpa-' + r)));
    inputs.Construction = use(czechia ? ['f'] : ['construction']);
    const result = {
        value: distribution(japan ? 'gdp-value-added' : 'gva', 'gva'),
        payroll: distribution(japan ? 'employee-compensation' : 'wages-and-salaries',
            czechia ? 'wages-and-salaries' : 'employee-compensation'),
        inputs
    };
    if (!japan) {
        result.employment = distribution('workplace-employment', czechia ? 'gva' : 'production-employment');
        result.investment = distribution('fixed-capital-formation', 'gva');
    }
    return result;
}

const industries = Object.fromEntries(['CZE', 'DEU', 'JPN'].map(country => [country, profile(country)]));
const evidence = opening.industrialTradeSources;
const trade = batch => series(records('bilateral-trade', batch));
const euro = series(evidence.packet);
const census = trade('us-census-canada-civil-hs6-imports-duties-and-monthly-totals-2000');
const months = Array.from({ length: 12 }, (_, i) => String(i + 1).padStart(2, '0'));
const chapters = [84, 85, 72, 87];
// The two IMF reporters measure overlapping flows with different valuations.
// Check both annual controls without adding them to the chapter-level orders.
const mirrors = {};
for (const [file, a, b] of [['usa-canada', 'USA', 'CAN'], ['china-japan', 'CHN', 'JPN']]) {
    const dots = trade(file + '-dots-annual-and-monthly-mirrors-1999-2001');
    const reporter = { USA: 'us', CAN: 'ca', CHN: 'cn', JPN: 'jp' };
    for (const [from, to] of [[a, b], [b, a]]) {
        function annual(origin, destination, measure) {
            const base = 'dots-' + reporter[origin] + '-' + reporter[destination] + '-' + measure;
            const total = dots(base + '-a-2000');
            assert(Math.abs(sum(months.map(m => dots(base + '-m-2000-' + m))) - total) < .001);
            return total;
        }
        mirrors[from + '-' + to] = Math.min(annual(from, to, 'exports'), annual(to, from, 'imports'));
    }
}
const routes = {};
for (const link of opening.industrialTrade) {
    const key = link.fromCountryId + '-' + link.toCountryId;
    const pair = key.toLowerCase();
    const bacifile = evidence.baciPackets.find(p => p.includes('hs96-' + pair + '-'));
    const baci = bacifile && series(bacifile);
    const annual = chapters.map(hs => baci ? baci('baci-hs96-' + pair + '-2000-chapter-' + hs + '-value') / 1000
        : euro(pair + '-goods-2000-' + hs + '-import-value') * evidence.usdPerEur2000 / 1e6);
    const total = sum(annual);
    if (baci) assert(total < mirrors[key]);
    assert(Math.abs(total * evidence.exportSubsetAssumption / 12 - link.monthlyValueUsdMillions) < .000001);
    const route = { weights: annual.map(value => value / total) };
    // Repeat the opening-year seasonal pattern. Keep BACI annual USD levels.
    if (pair.includes('jpn')) {
        const customs = trade('japan-customs-' + pair + '-civil-hs9-and-monthly-totals-1999-2001');
        const shape = chapters.map(hs => {
            const amount = m => customs('jpn-customs-' + pair + '-2000-chapter-' + hs + '-p' + m + '-value');
            const calendar = months.map(amount);
            assert.equal(sum(calendar), amount('00'));
            return calendar.map(v => v / amount('00') * 12);
        });
        route.months = months.map((_, m) => shape.map((season, i) => season[m] * route.weights[i]));
    } else if (pair.includes('can')) {
        // The U.S. monthly returns cover all merchandise, so the four headings
        // share one seasonal profile in each direction.
        const flow = pair === 'can-usa' ? 'imports' : 'exports';
        const calendar = months.map(m => census('census-usa-canada-official-trade-2000-' + m + '-' + flow));
        route.months = calendar.map(v => route.weights.map(w => w * v * 12 / sum(calendar)));
        if (pair === 'can-usa') {
            const amount = (hs, item) => census('can-usa-census-imports-2000-hs2-' + hs + '-' + item);
            route.assessed = chapters.map(hs => amount(hs, 'duty') / amount(hs, 'cvalue'));
            route.charges = chapters.map(hs => amount(hs, 'charge') / amount(hs, 'gvalue'));
        }
    }
    assert(route.weights.every(v => v > 0));
    if (route.months)
        for (let i = 0; i < chapters.length; i++)
            assert(Math.abs(sum(route.months.map(m => m[i])) / 12 - route.weights[i]) < 1e-10);
    routes[key] = route;
}
const file = 'data/catalogs/industrial-accounts-2000.json';
const result = { year: 2000, sources: [...sources], businessResearch, industries, chapters, routes };
const json = JSON.stringify(result, (_, v) => typeof v === 'number' ? Number(v.toPrecision(14)) : v, 2) + '\n';
if (process.argv.includes('--check')) assert.equal(readFileSync(file, 'utf8').replaceAll('\r\n', '\n'), json);
else writeFileSync(file, json);
console.log('Verified ' + Object.keys(industries).length + ' national profiles and ' + Object.keys(routes).length + ' trade routes.');
