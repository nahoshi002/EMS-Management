import { useQuery } from '@tanstack/react-query';
import { Alert, Button, Card, Input, Rate, Result, Space, Spin, Typography } from 'antd';
import { useState } from 'react';
import { useParams } from 'react-router-dom';
import { api, unwrap, type Schemas } from '@/api/client';
import { errorMessage } from '@/api/problem';
import { tx } from '@/i18n';
import { LanguageSwitch } from '@/shared/LanguageSwitch';

const t = tx.crm.publicSurvey;

/** Trang khảo sát hài lòng công khai (chốt 2026-11-14): không cần đăng nhập – mã trong đường dẫn là bằng chứng; trả lời một lần, trước hạn. */
export function PublicSurveyPage() {
  const { token = '' } = useParams();
  const [score, setScore] = useState(0);
  const [comment, setComment] = useState('');
  const [sending, setSending] = useState(false);
  const [error, setError] = useState<string | null>(null);
  const [done, setDone] = useState<Schemas['SurveyPublicDto'] | null>(null);
  const q = useQuery({
    queryKey: ['publicSurvey', token],
    queryFn: () => unwrap(api.GET('/api/v1/Public/Survey/{token}', { params: { path: { token } } })),
    retry: false,
  });
  const s = done ?? q.data;

  const submit = async () => {
    if (score < 1) {
      setError(t.pickScore);
      return;
    }
    setSending(true);
    setError(null);
    try {
      setDone(await unwrap(api.POST('/api/v1/Public/Survey/{token}', { params: { path: { token } }, body: { score, comment: comment.trim() || null } })));
    } catch (e) {
      setError(errorMessage(e));
    } finally {
      setSending(false);
    }
  };

  return (
    <div style={{ minHeight: '100vh', display: 'flex', flexDirection: 'column', alignItems: 'center', padding: '48px 16px', background: 'var(--ems-bg-layout)' }}>
      <Card title={t.title} style={{ width: '100%', maxWidth: 560 }}>
        {q.isLoading && <Spin />}
        {q.error && <Result status="warning" title={t.notFound} />}
        {s?.state === 'Answered' && <Result status="success" title={t.thanks} subTitle={s.score ? t.thanksDetail(s.score) : undefined} />}
        {s?.state === 'Expired' && <Result status="info" title={t.expired} />}
        {s?.state === 'Open' && (
          <Space direction="vertical" size="middle" style={{ width: '100%' }}>
            <Typography.Text>{t.greeting(s.contactName)}</Typography.Text>
            <Typography.Paragraph type="secondary">{t.intro(s.organisationName)}</Typography.Paragraph>
            <Typography.Title level={5}>{s.question}</Typography.Title>
            <Space direction="vertical">
              <Rate value={score} onChange={setScore} tooltips={[...t.scoreLabels]} style={{ fontSize: 32 }} aria-label={s.question} />
              {score > 0 && <Typography.Text type="secondary">{t.scoreLabels[score - 1]}</Typography.Text>}
            </Space>
            <Input.TextArea rows={4} maxLength={2000} showCount placeholder={t.comment} aria-label={t.comment} value={comment}
              onChange={(e) => setComment(e.target.value)} />
            {error && <Alert type="error" showIcon message={error} />}
            <Button type="primary" size="large" block loading={sending} onClick={submit}>{t.submit}</Button>
          </Space>
        )}
      </Card>
      <div style={{ marginTop: 12 }}><LanguageSwitch /></div>
    </div>
  );
}
