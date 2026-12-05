import asyncio
from app.schemas.resume import ParsedResumeResponse
from app.services.anonymizer_service import AnonymizerService
from app.services.llm_service import LLMService

class ResumePipelineService:
    def __init__(self):
        self.anonymizer = AnonymizerService()
        self.llm = LLMService()

    async def process_resume(self, raw_text: str) -> ParsedResumeResponse:
        anon_result = await asyncio.to_thread(self.anonymizer.process, raw_text)
        profile = await self.llm.extract_resume_data(anon_result.anonymized_text)

        return ParsedResumeResponse(
            schema_version="2.0",
            pii_vault=anon_result.entities,
            candidate_profile=profile,
            anonymized_text=anon_result.anonymized_text
        )