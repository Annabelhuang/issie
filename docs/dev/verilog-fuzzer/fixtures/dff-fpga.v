
module main (
	clk,
	D,
	Q);
input bit clk;
input bit D;
output bit Q;
reg DFF_STATE = 1'b0;

always @(posedge clk) DFF_STATE <= D;
assign Q = DFF_STATE;



endmodule
