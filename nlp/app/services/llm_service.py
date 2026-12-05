import json
import re
from openai import AsyncOpenAI
from app.core.config import settings
from app.schemas.resume import CandidateProfile, AiAssessment

SYSTEM_PROMPT = """Ты — экспертный HR-аналитик и технический рекрутер.
Проанализируй обезличенный текст резюме и извлеки глубокий структурированный профиль кандидата строго в формате JSON (без markdown-оберток ```json).

Требуемая структура JSON:
{
  "target_position": "строка (желаемая должность)",
  "grade": "Junior | Middle | Senior | Lead | Staff | Principal | Head",
  "total_experience_years": число (float, например 11.2),
  "avg_tenure_months": целое число (средняя длительность работы в одной компании в месяцах),
  "management": {
    "has_management_experience": boolean,
    "max_team_size": целое число или null,
    "managed_roles": ["массив ролей, которыми руководил"]
  },
  "compensation": [
    {
      "amount_min": целое число,
      "currency": "RUB | EUR | USD",
      "period": "month",
      "tax_type": "net | gross | null"
    }
  ],
  "logistics": {
    "current_city": "строка или null",
    "current_country": "строка или null",
    "work_formats": ["Удалённо | Офис | Гибрид | Релокация"],
    "relocation_targets": ["список городов"],
    "citizenship": ["список стран"],
    "work_permits": ["список разрешений на работу / ВНЖ"]
  },
  "domains": ["доменные области, например FinTech & Payments"],
  "experience_timeline": [
    {
      "company_placeholder": "название компании (как указано в тексте)",
      "location": "город / формат (на русском: Офис, Удалённо, Гибрид)",
      "role": "должность",
      "start_date": "YYYY-MM",
      "end_date": "YYYY-MM или present",
      "duration_months": целое число,
      "key_metrics": ["достижения с цифрами"],
      "stack": ["технологии на этом месте"]
    }
  ],
  "education": {
    "highest_degree": "строго одно из значений: Среднее | Среднее специальное | Неоконченное высшее | Высшее | Бакалавр | Магистр | Аспирантура / PhD (или null)",
    "institution": "вуз",
    "field_of_study": "строка (специальность / направление) или null",
    "graduation_year": целое число или null
  },
  "certifications": ["список сертификатов"],
  "skills": {
    "languages": ["языки программирования"],
    "databases_and_brokers": ["БД и брокеры сообщений"],
    "devops_and_cloud": ["DevOps, облака, мониторинг"],
    "architecture_and_api": ["архитектура, протоколы, методологии"]
  },
  "spoken_languages": [
    { "language": "Русский", "level": "Native | C2 | B2 | ..." }
  ],
  "ai_assessment": {
    "summary": "емкая выжимка профиля на 2-3 предложения с ключевыми метриками",
    "strengths": ["2-4 сильные стороны с опорой на факты из резюме"],
    "risks_or_notes": ["потенциальные риски или нюансы оформления/релокации"]
  }
}

Отвечай ТОЛЬКО валидным JSON. Если данных нет, для одиночных полей используй null, а для списков — только пустой массив [] (никогда не null).
В блоке skills указывай только короткие каноничные теги технологий (1-2 слова, например: "C#", ".NET", "PostgreSQL", "React", "TypeScript", "Docker", "Python") без описаний, версий и дублей.
Все текстовые описания (location, work_formats, citizenship, key_metrics, summary, strengths, risks_or_notes) пиши строго на русском языке (вместо office/remote/hybrid/relocation используй Офис/Удалённо/Гибрид/Релокация).
"""

class LLMService:
    def __init__(self):
        default_headers = {
            "HTTP-Referer": "https://recruitflow.local",
            "X-Title": "RecruitFlow HR Assistant"
        }
        self.client = AsyncOpenAI(
            api_key=settings.LLM_API_KEY,
            base_url=settings.LLM_BASE_URL,
            default_headers=default_headers,
            timeout=60.0
        )

    async def extract_resume_data(self, anonymized_text: str) -> CandidateProfile:
        if not settings.LLM_API_KEY or settings.LLM_API_KEY == "api-key":
            return CandidateProfile(
                target_position="Разработчик (тестовый режим)",
                ai_assessment=AiAssessment(
                    summary="Тестовая заглушка: укажите LLM_API_KEY в .env."
                )
            )

        try:
            response = await self.client.chat.completions.create(
                model=settings.LLM_MODEL,
                messages=[
                    {"role": "system", "content": SYSTEM_PROMPT},
                    {"role": "user", "content": f"Текст резюме:\n\n{anonymized_text}"}
                ],
                response_format={"type": "json_object"},
                temperature=0.0,
                max_tokens=4096
            )

            if not response.choices:
                raise RuntimeError("LLM вернула пустой список choices")

            raw_content = response.choices[0].message.content or "{}"
            clean_json = re.sub(r"^```(?:json)?\s*", "", raw_content.strip())
            clean_json = re.sub(r"\s*```$", "", clean_json)

            data = json.loads(clean_json)
            return CandidateProfile(**data)

        except Exception as e:
            raise RuntimeError(f"Ошибка обработки нейросетью: {str(e)}") from e
