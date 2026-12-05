from fastapi import APIRouter, Depends, HTTPException
from app.schemas.anonymization import AnonymizeRequest
from app.schemas.resume import ParsedResumeResponse
from app.services.pipeline_service import ResumePipelineService

router = APIRouter()

_pipeline_singleton = ResumePipelineService()

def get_pipeline() -> ResumePipelineService:
    return _pipeline_singleton

@router.post("/parse", response_model=ParsedResumeResponse, summary="Полный разбор резюме (Обезличивание + AI)")
async def parse_resume(
    request: AnonymizeRequest,
    pipeline: ResumePipelineService = Depends(get_pipeline)
):
    try:
        return await pipeline.process_resume(request.text)
    except RuntimeError as e:
        raise HTTPException(status_code=502, detail=str(e))
