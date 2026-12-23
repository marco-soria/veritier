import { getRiskPolicy, type RiskPolicy } from '../api/assessments.ts';
import { useLoad } from '../api/useLoad.ts';
import { LoadStatus } from '../components/LoadStatus.tsx';
import { Message } from '../components/ui/Message.tsx';
import { Table } from '../components/ui/Table.tsx';
import { countryName, labelFor, valueLabel } from '../customerFiles/labels.ts';
import { PageHeading } from '../layout/PageHeading.tsx';

const notes: Record<string, string> = {
  VolumeDoesNotFitOccupation: 'A student or a person without a job who declares 5,000 or more a month.',
  CountryRisk:
    'The highest risk of the nationality, the country of residence and the country that issued the document.',
  Screening: 'A hit is strong when the date of birth or the nationality matches too. Otherwise it is weak.',
};

export function RiskPolicyPage() {
  const [result, reload] = useLoad(getRiskPolicy);
  const policy = result?.kind === 'ok' ? result.value : null;

  return (
    <>
      <PageHeading>Risk policy</PageHeading>
      <Message>These are demo values for a portfolio project. They are not legal advice.</Message>
      <LoadStatus
        result={result}
        loading="Loading the risk policy…"
        error="The risk policy could not be loaded."
        onRetry={reload}
      />
      {policy && <Policy policy={policy} />}
    </>
  );
}

function Policy({ policy }: { policy: RiskPolicy }) {
  return (
    <>
      <p>
        Version {policy.version}. Each factor adds points, without a maximum. The total gives the due-diligence tier,
        and a rule can raise it.
      </p>
      <h2>Tiers</h2>
      <Table
        caption="Points and review of each tier"
        head={['Tier', 'Points', 'Review every']}
        rows={policy.tiers.map(({ tier, fromPoints, reviewEveryMonths }, index) => {
          const next = policy.tiers[index + 1];
          return {
            key: tier,
            cells: [
              labelFor('dueDiligenceTier', tier),
              next
                ? `${fromPoints.toString()} to ${(next.fromPoints - 1).toString()}`
                : `${fromPoints.toString()} or more`,
              `${reviewEveryMonths.toString()} months`,
            ],
          };
        })}
      />
      <Table
        caption="Rules that raise the tier, whatever the points"
        head={['Rule', 'Lowest tier']}
        rows={policy.rules.map(({ rule, lowestTier }) => ({
          key: rule,
          cells: [labelFor('tierRule', rule), labelFor('dueDiligenceTier', lowestTier)],
        }))}
      />
      <h2>Factors</h2>
      <div className="grid gap-x-8 gap-y-6 sm:grid-cols-2">
        {policy.factors.map(({ factor, values }) => (
          <div key={factor} className="space-y-2">
            <Table
              caption={labelFor('riskFactor', factor)}
              head={['Value', 'Points']}
              rows={values.map(({ value, points }) => ({ key: value, cells: [valueLabel(factor, value), points] }))}
            />
            {Object.hasOwn(notes, factor) && <p className="text-ink-muted">{notes[factor]}</p>}
          </div>
        ))}
      </div>
      <h2>Countries</h2>
      <p>
        Every real country has a standard risk: VeriTier does not rank them. Invented countries carry the risk instead.
      </p>
      <Table
        caption="Countries with another risk"
        head={['Country', 'Risk']}
        rows={policy.countries.map(({ code, risk }) => ({
          key: code,
          cells: [countryName(code), labelFor('countryRisk', risk)],
        }))}
      />
    </>
  );
}
