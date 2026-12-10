배달 로봇 모델 바꿔 끼우기 (2026-12-10)

어느 프리팹
- Assets/_Game/Prefabs/Hazards/DeliveryRobot.prefab

어느 자식
- 「Visual」: 겉모습만 들어 있어요. 지금은 사용자(팀)가 만든 GrabRobot_v3(Assets/_Game/Art/Modeling/Character/GrabRobot, NOTICE.txt)예요. 옛 Rover_1(CC0)은 파일만 남아 있어요.
- DeliveryRobotFistLook(프리팹 맨 위): 예고 때 Aim Arm(어깨)을 뒤로 당기고, 발사 때 Fist(주먹)를 집게 끝에 붙여 날려요. Fist 칸이 비면 아무것도 안 하고 기본 집게(Claw)가 보여요.
- 동작 스크립트(DeliveryRobotHazard)는 Visual 안의 모델을 판정에 쓰지 않아요. 판정은 Visual 밖의 것과 스크립트 값으로 정해요.
  - ClawOrigin(빈 오브젝트): 집게팔이 나가는 자리
  - Arm·Claw·WarningLine: 집게팔, 집게, 빨간 예고선
  - 몸 크기: DeliveryRobotHazard의 Body Half Extents(반 크기, 지금 옆 0.55·높이 0.6·앞뒤 0.75m). 프리팹을 고르면 초록 상자로 보여요.

바꾸는 법
1. 프리팹을 열고 Visual 아래의 GrabRobot_v3를 지워요.
2. 새 모델을 Visual 아래로 끌어 넣어요. Visual 자체의 위치·회전·크기는 그대로 두고, 새 모델 쪽만 움직여요.
3. 크기 맞추기: 새 모델의 Scale을 바꿔 초록 상자 안에 들어가게 해요.
   - 바닥은 y=0에 닿게 해요.
   - 정면은 +Z(파란 화살표) 쪽을 보게 해요. 빨간 사거리 선이 나가는 쪽이 앞이에요.
4. 재질: 새 모델 재질의 셰이더를 「DeliveryRider/Curved Lit」로 바꿔요. 안 바꾸면 휜 세상에서 멀리 있을 때 땅과 따로 떠 보여요.
5. 바퀴를 돌리고 싶으면 DeliveryRobotHazard의 Wheels 칸에 바퀴 오브젝트를 넣어요(바퀴 축 = 로컬 X). 비워 둬도 동작은 같아요.
6. 새 몸이 많이 크거나 작으면 Body Half Extents를 새 몸에 맞추고, ClawOrigin을 집게(주먹)가 나갈 자리로 옮겨요. 새 모델에 날릴 주먹이 있으면 DeliveryRobotFistLook의 Fist·Aim Arm 칸에 넣고, 없으면 비워요.

확인
- ucheck3.sh method DeliveryRider.Editor.RobotCheck.Batch 의 「Visual 아래 모델을 지워도 판정 부품이 그대로」 줄이 통과여야 해요.

주의
- 다른 게임 캐릭터의 모델·그림은 넣지 않아요. 팀이 직접 만든 모델이나 CC0 같은 자유 라이선스 모델만 쓰고, 출처·라이선스·받은 날짜를 모델 폴더의 LICENSE.txt에 적어요.
- 메뉴 「Delivery Rider/Apply Delivery Robot Hazard」는 이미 있는 프리팹을 덮어쓰지 않아요.
- DeliveryRobotInstaller.DressBatch는 지금 프리팹에 GrabRobot_v3를 다시 입혀요(Visual 아래를 지우고 넣음). RebuildBatch는 프리팹을 새로 만들어요. 둘 다 바꿔 끼운 다른 모델이 사라지니 주의해요.
