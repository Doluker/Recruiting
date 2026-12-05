import asyncio
from fastapi import APIRouter, Depends
from app.schemas.anonymization import AnonymizeRequest, AnonymizeResponse
from app.services.anonymizer_service import AnonymizerService

router = APIRouter()

def get_anonymizer() -> AnonymizerService:
    return AnonymizerService()

@router.post("/anonymize", response_model=AnonymizeResponse, summary="Обезличить резюме")
async def anonymize_resume(
    request: AnonymizeRequest,
    service: AnonymizerService = Depends(get_anonymizer)
):
    return await asyncio.to_thread(service.process, request.text)